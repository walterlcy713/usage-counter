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

namespace QuotaBot.App;

/// <summary>Command-line switches. <c>--smoke</c>, <c>--no-claude-spawn</c> and <c>--render-snapshots</c> are dev switches.</summary>
internal sealed record StartupArgs(string SettingsPath, int? SmokeSeconds, bool NoClaudeSpawn, string? RenderSnapshotsDir)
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
            Value("--render-snapshots") is { } dir ? Path.GetFullPath(dir) : null);
    }
}

public partial class App : Application
{
    private const string AppUserModelId = "velopack.QuotaBot";

    private StartupArgs _args = null!;
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private SettingsService? _settings;
    private ThemeService? _theme;
    private UsageHub? _hub;
    private WidgetWindow? _widget;
    private TrayService? _tray;
    private readonly WidgetVm _vm = new();
    private ImageSource? _robotFrame;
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
        Log.Init(_args.SmokeSeconds is null ? AppPaths.LogsDir : Path.Combine(settingsDir, "logs"));
        SetCurrentProcessExplicitAppUserModelID(AppUserModelId);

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

        Log.Info($"startup: version={typeof(App).Assembly.GetName().Version} settings={_args.SettingsPath} smoke={_args.SmokeSeconds?.ToString() ?? "off"} noClaudeSpawn={_args.NoClaudeSpawn}");
        StartShowListener();

        _settings = new SettingsService(_args.SettingsPath);
        _settings.Warning += message => Log.Warn(message);
        _settings.Changed += () => Dispatcher.BeginInvoke(OnSettingsChanged);
        if (_settings.LoadIssue is { } issue)
            Log.Warn(issue);
        Log.DebugEnabled = _settings.Current.Advanced.LogLevel == "debug";
        ApplyLanguage();

        _theme = new ThemeService();
        _theme.SystemThemeChanged += () => Dispatcher.BeginInvoke(Refresh);
        _robotFrame = WidgetVm.LoadFrame(WidgetVm.RobotAsset("idle_chill"));

        _hub = new UsageHub(Dispatcher, _settings, _args.NoClaudeSpawn);
        _hub.Updated += Refresh;

        _widget = new WidgetWindow(_vm, _settings);
        _widget.IsVisibleChanged += (_, _) => _tray?.Rebuild();
        _widget.DpiChanged += (_, _) => Refresh();
        Refresh();
        _widget.Show();

        var startupFolder = _args.SmokeSeconds is null
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Path.Combine(settingsDir, "Startup");
        // Smoke runs never read or write the real Task Manager StartupApproved key.
        var approvedKey = _args.SmokeSeconds is null ? StartupShortcut.ApprovedKeyPath : @"Software\QuotaBotSmoke\StartupApproved";
        _tray = new TrayService(_settings, new StartupShortcut(startupFolder, Environment.ProcessPath!, approvedKey),
            () => _widget.IsVisible, SetWidgetVisible, () => ShutdownApp("exit requested"));
        Log.Info("tray created");

        _hub.Start();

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
        if (_settings.LoadIssue is { } issue)
            Log.Warn(issue);
        Log.DebugEnabled = _settings.Current.Advanced.LogLevel == "debug";
        ApplyLanguage();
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
        var providers = ProviderVm.Build(Loc.Instance, _hub.Tracker.Views(now, shown), now,
            noticeOnly: shown.Where(_hub.IsLoggedOut).ToList());
        var dpi = _widget?.DpiScale ?? 1.0;
        _vm.Set(providers, s.View, ThemeService.IsDark(s.Theme), s.Opacity, Loc.Instance["NotConnected"],
            Placement.RobotDip(s.Robot.Scale, dpi), _robotFrame);
    }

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
        Log.Info($"shutdown: {reason}");
        _shuttingDown = true;
        _hub?.Dispose();
        _tray?.Dispose();
        _theme?.Dispose();
        _settings?.Dispose();
        _widget?.Close();
        Shutdown(0);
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
