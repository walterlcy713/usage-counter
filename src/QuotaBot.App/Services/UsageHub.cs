using System.Globalization;
using System.Windows.Threading;
using QuotaBot.Core.Claude;
using QuotaBot.Core.Codex;
using QuotaBot.Core.Settings;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Services;

/// <summary>
/// Wires the Core sources to the <see cref="UsageTracker"/>: Codex via <see cref="CodexSource"/>,
/// Claude via <see cref="ClaudePollLoop"/> over <see cref="ClaudeUsagePoller"/> (or Claude Code's
/// cache alone with <c>--no-claude-spawn</c>). All tracker access happens on the UI thread.
/// </summary>
public sealed class UsageHub : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly bool _noClaudeSpawn;
    private readonly DispatcherTimer _tick;

    private CodexSource? _codex;
    private string? _codexHome;
    private bool _codexConnected;

    private CancellationTokenSource? _claudeCts;
    private ClaudePollLoop? _claudeLoop;
    private (bool Polling, int Minutes, string? ConfigDir)? _claudeConfig;
    private string? _stateFile;
    private FileSystemWatcher? _stateWatcher;
    private bool _claudeConnected;
    private bool _claudeLoggedOut;
    private bool _claudeCliFound;
    private string? _claudeAccount;
    private UsageCommandOutcome? _claudeLastOutcome;

    private readonly Dictionary<Provider, string?> _notConnectedReason = [];

    public UsageHub(Dispatcher dispatcher, SettingsService settings, bool noClaudeSpawn)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _noClaudeSpawn = noClaudeSpawn;
        Tracker = new UsageTracker(settings.Current.Alerts.ThresholdPercent);
        _tick = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
    }

    public UsageTracker Tracker { get; }

    /// <summary>Raised on the UI thread whenever the views may have changed.</summary>
    public event Action? Updated;

    /// <summary>Raised on the UI thread with each non-empty batch of tracker events (after Apply, Tick or ReportLoggedOut), before <see cref="Updated"/>.</summary>
    public event Action<IReadOnlyList<UsageEvent>>? EventsRaised;

    public bool IsConnected(Provider provider) => provider == Provider.ClaudeCode ? _claudeConnected : _codexConnected;

    /// <summary>Connected but logged out (the Card shows the /login notice even without a Snapshot).</summary>
    public bool IsLoggedOut(Provider provider) => provider == Provider.ClaudeCode && _claudeConnected && _claudeLoggedOut;

    public void Start()
    {
        Reconfigure();
        _tick.Start();
    }

    /// <summary>Applies the current settings: Codex home, Claude polling, interval, config dir, threshold.</summary>
    public void Reconfigure()
    {
        var s = _settings.Current;
        Tracker.AlertThresholdPercent = s.Alerts.ThresholdPercent;
        ConfigureCodex(s);
        ConfigureClaude(s);
        Updated?.Invoke();
    }

    private void Tick()
    {
        Emit(Tracker.Tick(DateTimeOffset.Now));
        Updated?.Invoke();
    }

    private void Emit(IReadOnlyList<UsageEvent> events)
    {
        foreach (var e in events)
            Log.Info($"event: {e}");
        if (events.Count > 0)
            EventsRaised?.Invoke(events);
    }

    // ---------------- Codex ----------------

    private void ConfigureCodex(AppSettings s)
    {
        var home = CodexPaths.Home(s.Advanced.CodexHome);
        if (home == _codexHome && _codex is not null)
            return;

        _codex?.Dispose();
        Tracker.Forget(Provider.Codex);
        _codexHome = home;
        _codexConnected = CodexPaths.IsConnected(home);
        SetNotConnected(Provider.Codex, _codexConnected ? null : $"no sessions folder under {home}");

        _codex = new CodexSource(home, TimeProvider.System, TimeSpan.FromSeconds(30));
        _codex.SnapshotChanged += snapshot => _dispatcher.BeginInvoke(() => ApplySnapshot(snapshot));
        _codex.RefreshFailed += e => Log.Warn($"codex refresh failed: {e.GetType().Name}: {e.Message}");
        _codex.Start();
        Log.Info($"codex source started: home={home} connected={_codexConnected}");
    }

    // ---------------- Claude ----------------

    private void ConfigureClaude(AppSettings s)
    {
        var config = (s.Providers.ClaudeCode.Polling, s.Advanced.ClaudePollMinutes, s.Advanced.ClaudeConfigDir);
        if (_claudeConfig == config)
            return;
        _claudeConfig = config;

        StopClaude();
        var stateFile = ClaudePaths.GlobalStateFile(config.ClaudeConfigDir);
        if (stateFile != _stateFile)
        {
            // A different Claude config: forget the old logout pause and its data.
            _claudeLoggedOut = false;
            _claudeAccount = null;
            if (_claudeLastOutcome != UsageCommandOutcome.SentToModel)
                _claudeLastOutcome = null;
            Tracker.Forget(Provider.ClaudeCode);
        }
        _stateFile = stateFile;
        _claudeCliFound = _noClaudeSpawn || ClaudePaths.FindCli() is not null;

        if (!config.Polling || _claudeLastOutcome == UsageCommandOutcome.SentToModel)
        {
            UpdateClaudeConnected();
            return;
        }

        var interval = TimeSpan.FromMinutes(config.ClaudePollMinutes);
        var poller = new ClaudeUsagePoller(stateFile,
            new ClaudeUsageCommand(AppPaths.ClaudeProbeCwd, TimeSpan.FromSeconds(20), config.ClaudeConfigDir), interval);
        var timer = new PeriodicTimer(interval);
        var cts = _claudeCts = new CancellationTokenSource();
        var loop = _claudeLoop = new ClaudePollLoop(
            ct => _noClaudeSpawn ? Task.Run(() => CacheOnly(stateFile), ct) : Task.Run(() => poller.PollAsync(DateTimeOffset.Now, ct), ct),
            () => ClaudeUsageCache.Read(stateFile),
            ct => timer.WaitForNextTickAsync(ct).AsTask(),
            () => DateTimeOffset.Now,
            ClaudePollLoop.MinGap(interval),
            (wait, ct) => Task.Delay(wait, ct));
        loop.Polled += (report, account, duration) =>
        {
            if (!cts.IsCancellationRequested)
                OnClaudePolled(report, account, duration);
        };
        loop.Resumed += () =>
        {
            if (cts.IsCancellationRequested)
                return;
            Log.Info("claude logout pause ended; polling resumed");
            _claudeLoggedOut = false;
            UpdateClaudeConnected();
            Updated?.Invoke();
        };
        WatchStateFile(stateFile, loop);
        Log.Info($"claude polling started: state={stateFile} every={config.ClaudePollMinutes}m spawn={!_noClaudeSpawn} cli={_claudeCliFound}");
        _ = RunLoopAsync(loop, timer, cts.Token);
    }

    private static async Task RunLoopAsync(ClaudePollLoop loop, PeriodicTimer timer, CancellationToken ct)
    {
        using (timer)
        {
            try
            {
                await loop.RunAsync(ct);
            }
            catch (Exception e)
            {
                Log.Error($"claude loop failed: {e}");
            }
        }
    }

    /// <summary><c>--no-claude-spawn</c>: Claude Code's cache stands in for a poll.</summary>
    private static PollReport CacheOnly(string stateFile)
    {
        var state = ClaudeUsageCache.Read(stateFile);
        return state.AccountUuid is null
            ? new PollReport(PollDecision.NotLoggedIn, null, null, null)
            : new PollReport(PollDecision.UsedCache, DateTimeOffset.Now - state.Cached?.ObservedAt, null, state.Cached);
    }

    private void StopClaude()
    {
        _claudeCts?.Cancel();
        _claudeCts?.Dispose();
        _claudeCts = null;
        _claudeLoop = null;
        _stateWatcher?.Dispose();
        _stateWatcher = null;
    }

    private void WatchStateFile(string stateFile, ClaudePollLoop loop)
    {
        var dir = Path.GetDirectoryName(stateFile);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return;
        try
        {
            _stateWatcher = new FileSystemWatcher(dir, Path.GetFileName(stateFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            _stateWatcher.Changed += (_, _) => loop.StateFileChanged();
            _stateWatcher.Created += (_, _) => loop.StateFileChanged();
            _stateWatcher.Renamed += (_, _) => loop.StateFileChanged();
            _stateWatcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            Log.Warn($"cannot watch {stateFile}: {e.Message}");
        }
    }

    private void OnClaudePolled(PollReport report, string? account, TimeSpan duration)
    {
        var outcome = report.Command?.Outcome;
        Log.Info($"claude poll: decision={report.Decision} outcome={outcome?.ToString() ?? "-"} " +
            $"seconds={duration.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture)} " +
            $"loggedIn={account is not null} snapshot={Describe(report.Snapshot)}");

        _claudeAccount = account;
        if (outcome is { } o)
        {
            _claudeCliFound = o != UsageCommandOutcome.CliNotFound;
            _claudeLastOutcome = o;
        }

        switch (outcome)
        {
            case UsageCommandOutcome.LoggedOut:
                _claudeLoggedOut = true;
                Emit(Tracker.ReportLoggedOut(Provider.ClaudeCode));
                Log.Info("claude logged out; polling paused until Claude Code's state file changes");
                break;
            case UsageCommandOutcome.SentToModel:
                Log.Error($"claude /usage was sent to the model ({report.Command!.Detail}); polling disabled for this session");
                break;
            case not null:
                _claudeLoggedOut = false;
                break;
        }
        if (report.Decision == PollDecision.NotLoggedIn)
            _claudeLoggedOut = false;

        UpdateClaudeConnected();
        if (report.Snapshot is not null && _claudeConnected)
            ApplySnapshot(report.Snapshot);
        else
            Updated?.Invoke();
    }

    private void UpdateClaudeConnected()
    {
        var (connected, reason) = ClaudeConnection.Decide(_claudeCliFound, _claudeAccount,
            _settings.Current.Providers.ClaudeCode.Polling, _claudeLastOutcome);
        if (_claudeConnected && !connected)
            _claudeLoggedOut = false;
        _claudeConnected = connected;
        SetNotConnected(Provider.ClaudeCode, reason);
    }

    private void SetNotConnected(Provider provider, string? reason)
    {
        if (_notConnectedReason.TryGetValue(provider, out var last) && last == reason)
            return;
        _notConnectedReason[provider] = reason;
        Log.Info(reason is null ? $"{provider}: connected" : $"{provider}: not connected: {reason}");
    }

    private void ApplySnapshot(Snapshot snapshot)
    {
        if (snapshot.Provider == Provider.Codex)
        {
            if (!_codexConnected && _codexHome is not null && CodexPaths.IsConnected(_codexHome))
            {
                _codexConnected = true;
                SetNotConnected(Provider.Codex, null);
            }
            Log.Info($"codex snapshot: {Describe(snapshot)}");
        }
        Emit(Tracker.Apply(snapshot, DateTimeOffset.Now));
        Updated?.Invoke();
    }

    private static string Describe(Snapshot? snapshot)
    {
        if (snapshot is null)
            return "none";
        var windows = string.Join(", ", snapshot.Windows.Select(w =>
            $"{w.Id} {w.UsedPercent.ToString("0.#", CultureInfo.InvariantCulture)}% resets {Local(w.ResetsAt)}"));
        return $"{snapshot.Source} observed {Local(snapshot.ObservedAt)} [{windows}]";
    }

    private static string Local(DateTimeOffset? time) =>
        time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:sszzz", CultureInfo.InvariantCulture) ?? "-";

    public void Dispose()
    {
        _tick.Stop();
        StopClaude();
        _codex?.Dispose();
    }
}
