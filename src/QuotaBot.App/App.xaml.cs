using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using QuotaBot.App.Dev;
using QuotaBot.App.Localization;
using QuotaBot.App.Presentation;
using QuotaBot.App.Services;
using QuotaBot.App.Views;
using QuotaBot.Core.Settings;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App;

/// <summary>
/// Command-line switches. <c>--smoke</c>, <c>--no-claude-spawn</c>, <c>--render-snapshots</c>, <c>--view</c>,
/// <c>--bubble-every-seconds</c> and <c>--toast-test</c> are dev switches.
/// </summary>
internal sealed record StartupArgs(string SettingsPath, int? SmokeSeconds, bool NoClaudeSpawn, string? RenderSnapshotsDir,
    View? ViewOverride = null, int? BubbleEverySeconds = null, bool ToastTest = false)
{
    public static StartupArgs Parse(string[] args)
    {
        string? Value(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        return new StartupArgs(
            Path.GetFullPath(Value("--settings") ?? AppPaths.SettingsFile),
            int.TryParse(Value("--smoke"), out var seconds) ? seconds : null,
            args.Contains("--no-claude-spawn"),
            Value("--render-snapshots") is { } dir ? Path.GetFullPath(dir) : null,
            Enum.TryParse<View>(Value("--view"), ignoreCase: true, out var view) ? view : null,
            int.TryParse(Value("--bubble-every-seconds"), out var bubble) && bubble > 0 ? bubble : null,
            args.Contains("--toast-test"));
    }
}

public partial class App : Application
{
    private const string AppUserModelId = ToastService.AppUserModelId;

    private StartupArgs _args = null!;
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private SettingsService? _settings;
    private ThemeService? _theme;
    private UsageHub? _hub;
    private WidgetWindow? _widget;
    private TrayService? _tray;
    private readonly WidgetVm _vm = new();
    private UpdateService? _updates;
    private RobotController? _robot;
    private AlertService? _alerts;
    private BubbleEngine? _bubbles;
    private ClaudeReminders? _reminders;
    private bool _introDue;
    private bool? _lastRemind;
    private bool _consentOpen;
    private static readonly TimeSpan IntroDelay = TimeSpan.FromSeconds(5);
    private string? _appliedLanguage;
    private volatile bool _shuttingDown;
    private bool _started;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _args = StartupArgs.Parse(e.Args);
        HookUnhandledExceptions();
        StartupGuard.Run(StartCore, OnStartupFailed);
    }

    private void StartCore()
    {
        if (_args.RenderSnapshotsDir is { } snapshotDir)
        {
            var written = SnapshotRenderer.Render(snapshotDir);
            Console.WriteLine($"rendered {written} snapshots to {snapshotDir}");
            Shutdown(0);
            return;
        }

        var settingsDir = Path.GetDirectoryName(_args.SettingsPath)!;
        // Dev runs (smoke, toast test) log next to their temp settings, never into the real logs folder.
        Log.Init(_args.SmokeSeconds is null && !_args.ToastTest ? AppPaths.LogsDir : Path.Combine(settingsDir, "logs"));
        SetCurrentProcessExplicitAppUserModelID(AppUserModelId);

        if (_args.ToastTest)
        {
            var shown = new ToastService().Show("QuotaBot test");
            Log.Info($"toast test: {(shown ? "shown" : "failed (see warning above)")}");
            Shutdown(0);
            return;
        }

        var hash = PathHash(_args.SettingsPath);
        _mutex = new Mutex(initiallyOwned: true, $@"Local\QuotaBot.{hash}", out var createdNew);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\QuotaBot.Show.{hash}");
        if (!createdNew)
        {
            _showEvent.Set();
            Log.Info($"already running, signalled (settings={_args.SettingsPath})");
            _mutex.Dispose();
            _mutex = null;
            Shutdown(0);
            return;
        }

        Log.Info($"startup: version={Version()} settings={_args.SettingsPath} smoke={_args.SmokeSeconds?.ToString() ?? "off"} noClaudeSpawn={_args.NoClaudeSpawn}");
        StartShowListener();

        _settings = new SettingsService(_args.SettingsPath);
        _settings.Warning += message => Log.Warn(message);
        _settings.Changed += () => Dispatcher.BeginInvoke(OnSettingsChanged);
        if (_settings.LoadIssue is { } issue)
            Log.Warn(issue);
        foreach (var warning in _settings.LoadWarnings)
            Log.Warn($"settings: {warning}");
        Log.DebugEnabled = _settings.Current.Advanced.LogLevel == "debug";
        ApplyLanguage();

        _theme = new ThemeService();
        _theme.SystemThemeChanged += () => Dispatcher.BeginInvoke(Refresh);
        _reminders = new ClaudeReminders(() => _settings.Current, _settings.Update, () => DateTimeOffset.Now);
        _vm.TurnOnPollingCommand = new RelayCommand(RequestPollingOn);
        // Smoke runs keep the in-flight marker next to their temp settings, like their logs.
        var inflightMarker = Path.Combine(_args.SmokeSeconds is null ? AppPaths.Root : settingsDir, Core.Claude.ClaudeSpawnMarker.FileName);
        _hub = new UsageHub(Dispatcher, _settings, _args.NoClaudeSpawn, new ToastService(), inflightMarker);
        _hub.Updated += Refresh;
        _hub.EventsRaised += OnUsageEvents;

        _widget = new WidgetWindow(_vm, _settings);
        _widget.IsVisibleChanged += (_, _) =>
        {
            _tray?.Rebuild();
            UpdateRobotActive();
        };
        _widget.DpiChanged += (_, _) => Refresh();

        _bubbles = new BubbleEngine(Loc.Instance, () => DateTimeOffset.Now, new Random());
        _robot = new RobotController(_widget.Panel.Robot, RobotSprites.LoadDefault(), _bubbles,
            () => _hub.Tracker.Mood(DateTimeOffset.Now, ShownProviders()), BubbleViews, ShownProviders, () => DateTimeOffset.Now,
            verbose: _args.SmokeSeconds is not null, reminder: RobotPollingHint);
        _widget.Clicked += _robot.OnClicked;
        _alerts = new AlertService(() => _settings.Current.Alerts, new ToastService(), e => _bubbles.EventLine(e, AllViews()));
        ApplyBubbleInterval();

        Refresh();
        _widget.Show();

        var startupFolder = _args.SmokeSeconds is null
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Path.Combine(settingsDir, "Startup");
        // Smoke runs never read or write the real Task Manager StartupApproved key.
        var approvedKey = _args.SmokeSeconds is null ? StartupShortcut.ApprovedKeyPath : @"Software\QuotaBotSmoke\StartupApproved";
        var repoUrl = UpdateService.RepoUrl(typeof(App).Assembly);
        _updates = new UpdateService(repoUrl is null ? null : new VelopackUpdater(repoUrl),
            () => _settings.Current.Updates.AutoCheck, (span, ct) => Task.Delay(span, ct))
        {
            BeforeRestart = () => DisposeServices("restart to update"),
            AfterRestartFailed = OnRestartToUpdateFailed,
        };
        _updates.StateChanged += () => Dispatcher.BeginInvoke(() =>
        {
            if (!_shuttingDown)
                _tray?.Rebuild();
        });
        _tray = new TrayService(_settings, new StartupShortcut(startupFolder, Environment.ProcessPath!, approvedKey), _updates,
            () => _widget.IsVisible, SetWidgetVisible, () => ShutdownApp("exit requested"), RequestPollingOn);
        Log.Info("tray created");

        _hub.Start();
        _updates.Start();

        // The first-run intro balloon waits ~5 s, so the cache read has reported whether Claude is Connected.
        var introTimer = new DispatcherTimer { Interval = IntroDelay };
        introTimer.Tick += (_, _) =>
        {
            introTimer.Stop();
            if (_settings.Current.Hints.PollingIntroShown)
            {
                Log.Info("polling intro balloon: already shown on an earlier run");
                return;
            }
            _introDue = true;
            TryShowPollingIntro();
        };
        introTimer.Start();

        if (_args.SmokeSeconds is { } smoke)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(smoke) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                ShutdownApp("smoke finished");
            };
            timer.Start();
        }
        _started = true;
    }

    /// <summary>Startup failed: report it, free the single-instance mutex and exit non-zero.</summary>
    private void OnStartupFailed(Exception error)
    {
        if (Log.IsInitialized)
            Log.Error($"startup failed: {error}");
        else
            StartupGuard.WriteFallback(StartupGuard.FallbackLogPath, error);
        _shuttingDown = true;
        try
        {
            _robot?.Dispose();
            _updates?.Dispose();
            _hub?.Dispose();
            _tray?.Dispose();
            _theme?.Dispose();
            _settings?.Dispose();
            _widget?.Close();
        }
        catch (Exception cleanup)
        {
            if (Log.IsInitialized)
                Log.Warn($"cleanup after failed startup: {cleanup.Message}");
        }
        ReleaseMutex();
        Shutdown(1);
    }

    private void OnSettingsChanged()
    {
        if (_settings is null || _shuttingDown)
            return;
        Log.DebugEnabled = _settings.Current.Advanced.LogLevel == "debug";
        ApplyLanguage();
        ApplyBubbleInterval();
        _hub?.Reconfigure();
        _widget?.ApplySettings();
        Refresh();
        _tray?.Rebuild();
    }

    private void ApplyLanguage()
    {
        var language = _settings!.Current.Language;
        if (language == _appliedLanguage)
            return;
        _appliedLanguage = language;
        Loc.Instance.SetLanguage(language);
    }

    /// <summary>Rebuilds the panel view model from the tracker, settings and theme.</summary>
    private void Refresh()
    {
        if (_settings is null || _hub is null || _shuttingDown)
            return;
        var s = _settings.Current;
        var now = DateTimeOffset.Now;
        var shown = ProviderVm.Shown(s, _hub.IsConnected);
        var claudeShown = shown.Contains(Provider.ClaudeCode);
        var remind = claudeShown && _reminders!.Active(_hub.ClaudeObservedAt);
        LogReminderChange(remind, claudeShown);
        var providers = ProviderVm.Build(Loc.Instance, _hub.Tracker.Views(now, shown), now,
            noticeOnly: shown.Where(_hub.IsLoggedOut).ToList(),
            claude: new ClaudeExtras(claudeShown, remind, _hub.ClaudeNoticeKey));
        var dpi = _widget?.DpiScale ?? 1.0;
        var view = CurrentView();
        _vm.Set(providers, view, ThemeService.IsDark(s.Theme), s.Opacity, Loc.Instance["NotConnected"],
            Placement.RobotDip(s.Robot.Scale, dpi));
        _robot?.OnUpdated();
        UpdateRobotActive();
        TryShowPollingIntro();
    }

    // ---------------- Claude usage polling: consent and reminders (decision 020) ----------------

    /// <summary>
    /// The tray item or the Card link: the consent dialog when no consent is recorded (only "Turn on" enables
    /// polling); with a recorded consent polling is turned on at once.
    /// </summary>
    private void RequestPollingOn()
    {
        if (_settings is null || _shuttingDown || _consentOpen || _settings.Current.Providers.ClaudeCode.Polling)
            return;
        _consentOpen = true;
        try
        {
            var settings = _settings;
            var shown = PollingConsent.RequestOn(settings.Current, settings.Update, () =>
            {
                var dialog = new PollingConsentWindow(Loc.Instance, ThemeService.IsDark(settings.Current.Theme),
                    settings.Current.Advanced.ClaudePollMinutes);
                if (_widget is { IsLoaded: true })
                    dialog.Owner = _widget;
                var accepted = dialog.ShowDialog() == true;
                Log.Info($"claude usage polling consent: {(accepted ? "turn on" : "cancel")}");
                return accepted;
            }, DateTimeOffset.Now);
            if (!shown)
                Log.Info("claude usage polling turned on (consent already recorded; no dialog)");
        }
        finally
        {
            _consentOpen = false;
        }
        _tray?.Rebuild();
    }

    private void LogReminderChange(bool remind, bool claudeShown)
    {
        if (_lastRemind == remind)
            return;
        _lastRemind = remind;
        var observed = _hub?.ClaudeObservedAt;
        var age = observed is { } at ? $"{(DateTimeOffset.Now - at).TotalMinutes:0} min" : "none";
        Log.Info($"claude polling reminder: active={remind} (polling={_settings!.Current.Providers.ClaudeCode.Polling} " +
            $"shown={claudeShown} snapshotAge={age})");
    }

    /// <summary>The Robot's reminder Bubble, at most once per 24 h (persisted in hints.lastPollingHintAt).</summary>
    private Bubble? RobotPollingHint()
    {
        if (_hub is null || _reminders is null || _bubbles is null || !ShownProviders().Contains(Provider.ClaudeCode))
            return null;
        var observed = _hub.ClaudeObservedAt;
        if (!_reminders.TryTakeRobotHint(observed))
            return null;
        Log.Info("claude polling reminder: robot hint bubble");
        return _bubbles.PollingHint(observed);
    }

    /// <summary>The one-time first-run tray balloon, once Claude is Connected (persisted in hints.pollingIntroShown).</summary>
    private void TryShowPollingIntro()
    {
        if (!_introDue || _hub is null || _tray is null || _reminders is null || _shuttingDown)
            return;
        if (!_reminders.TryTakeIntro(_hub.IsConnected(Provider.ClaudeCode), _hub.ClaudeObservedAt))
            return;
        _introDue = false;
        var message = Loc.Instance["PollingIntroBalloon"];
        _tray.ShowBalloon(message);
        Log.Info($"polling intro balloon shown: {message}");
    }

    /// <summary>The settings View, unless <c>--view</c> overrides it for this run.</summary>
    private View CurrentView() => _args.ViewOverride ?? _settings!.Current.View;

    private void UpdateRobotActive() =>
        _robot?.SetActive(!_shuttingDown && _widget is { IsVisible: true } && CurrentView() == View.Robot);

    private void ApplyBubbleInterval()
    {
        if (_bubbles is null || _settings is null)
            return;
        _bubbles.Interval = BubbleEngine.IntervalFrom(_settings.Current.Robot.BubbleIntervalMinutes, _args.BubbleEverySeconds);
    }

    /// <summary>The Providers shown in the widget (Connected and visible): the one set Mood and Bubbles use.</summary>
    private IReadOnlyList<Provider> ShownProviders() =>
        _hub is null || _settings is null ? [] : ProviderVm.Shown(_settings.Current, _hub.IsConnected);

    private IReadOnlyList<ProviderView> BubbleViews() =>
        _hub is null ? [] : _hub.Tracker.Views(DateTimeOffset.Now, ShownProviders());

    private IReadOnlyList<ProviderView> AllViews() =>
        _hub is null ? [] : _hub.Tracker.Views(DateTimeOffset.Now, [Provider.ClaudeCode, Provider.Codex]);

    /// <summary>Tracker events: toasts, Robot one-shots and the event Bubble.</summary>
    private void OnUsageEvents(IReadOnlyList<UsageEvent> events)
    {
        if (_shuttingDown)
            return;
        _alerts?.Handle(events);
        _robot?.OnEvents(events);
    }

    private static string Version() =>
        typeof(App).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
        ?? typeof(App).Assembly.GetName().Version?.ToString() ?? "?";

    private void SetWidgetVisible(bool visible)
    {
        if (_widget is null)
            return;
        if (visible)
            _widget.ShowAndActivate();
        else
            _widget.Hide();
    }

    private void StartShowListener()
    {
        var handle = _showEvent!;
        var thread = new Thread(() =>
        {
            while (!_shuttingDown)
            {
                try
                {
                    if (!handle.WaitOne(TimeSpan.FromSeconds(1)))
                        continue;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                if (_shuttingDown)
                    return;
                Dispatcher.BeginInvoke(() =>
                {
                    Log.Info("show requested");
                    SetWidgetVisible(true);
                });
            }
        })
        { IsBackground = true, Name = "QuotaBot show listener" };
        thread.Start();
    }

    private void ShutdownApp(string reason)
    {
        if (_shuttingDown)
            return;
        DisposeServices(reason);
        Shutdown(0);
    }

    /// <summary>
    /// "Restart to update" already disposed the tray and widget, then applying failed: exit with code 1 and free the
    /// single-instance mutex so the user can simply relaunch.
    /// </summary>
    private void OnRestartToUpdateFailed(Exception error)
    {
        var message = $"restart to update failed; exiting: {error}";
        if (Log.IsInitialized)
            Log.Error(message);
        else
            StartupGuard.WriteFallback(StartupGuard.FallbackLogPath, error);
        ReleaseMutex();
        Shutdown(1);
    }

    /// <summary>Stops timers and services and removes the tray icon; used by Exit, smoke and "Restart to update".</summary>
    private void DisposeServices(string reason)
    {
        Log.Info($"shutdown: {reason}");
        _shuttingDown = true;
        _robot?.Dispose();
        _updates?.Dispose();
        _hub?.Dispose();
        _tray?.Dispose();
        _theme?.Dispose();
        _settings?.Dispose();
        _widget?.Close();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        ReleaseMutex();
        _showEvent?.Dispose();
        base.OnExit(e);
    }

    private void ReleaseMutex()
    {
        if (_mutex is null)
            return;
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
        _mutex = null;
    }

    private void HookUnhandledExceptions()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error($"UNHANDLED (dispatcher): {e.Exception}");
            // Before startup completes, let it crash: a half-started App must not linger holding the mutex.
            e.Handled = _started;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error($"UNHANDLED (appdomain): {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error($"UNHANDLED (task): {e.Exception}");
            e.SetObserved();
        };
    }

    private static string PathHash(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SetCurrentProcessExplicitAppUserModelID(string appId);
}
