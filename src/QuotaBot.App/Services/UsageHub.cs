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
/// Claude via <see cref="ClaudeUsagePoller"/> (or Claude Code's cache alone with <c>--no-claude-spawn</c>).
/// All tracker access happens on the UI thread.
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

    private CancellationTokenSource? _claudeLoop;
    private (bool Polling, int Minutes, string? ConfigDir)? _claudeConfig;
    private string? _stateFile;
    private FileSystemWatcher? _stateWatcher;
    private TaskCompletionSource? _stateFileChanged;
    private bool _claudeConnected;
    private bool _claudeLoggedOut;
    private bool _claudeDisabledForSession;
    private string? _claudeAccount;
    private bool _claudeCliFound;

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

    /// <summary>Tracker events from Apply/Tick (consumed by round 3: Bubbles, toasts, Robot).</summary>
    public event Action<IReadOnlyList<UsageEvent>>? EventsRaised;

    public bool IsConnected(Provider provider) => provider == Provider.ClaudeCode ? _claudeConnected : _codexConnected;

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
        Raise(Tracker.Tick(DateTimeOffset.Now));
        Updated?.Invoke();
    }

    private void Raise(IReadOnlyList<UsageEvent> events)
    {
        if (events.Count == 0)
            return;
        foreach (var e in events)
            Log.Info($"event: {e}");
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

        _claudeLoop?.Cancel();
        _claudeLoop = null;
        _stateWatcher?.Dispose();
        _stateWatcher = null;

        _stateFile = ClaudePaths.GlobalStateFile(config.ClaudeConfigDir);
        _claudeCliFound = _noClaudeSpawn || ClaudePaths.FindCli() is not null;
        WatchStateFile(_stateFile);

        if (!config.Polling || _claudeDisabledForSession)
        {
            UpdateClaudeConnected();
            return;
        }

        var cts = _claudeLoop = new CancellationTokenSource();
        _ = RunClaudeLoopAsync(_stateFile, config.ClaudePollMinutes, config.ClaudeConfigDir, cts.Token);
    }

    private void WatchStateFile(string stateFile)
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
            FileSystemEventHandler onChange = (_, _) => _stateFileChanged?.TrySetResult();
            _stateWatcher.Changed += onChange;
            _stateWatcher.Created += onChange;
            _stateWatcher.Renamed += (_, _) => _stateFileChanged?.TrySetResult();
            _stateWatcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            Log.Warn($"cannot watch {stateFile}: {e.Message}");
        }
    }

    private async Task RunClaudeLoopAsync(string stateFile, int minutes, string? configDir, CancellationToken ct)
    {
        var interval = TimeSpan.FromMinutes(minutes);
        var poller = new ClaudeUsagePoller(stateFile,
            new ClaudeUsageCommand(AppPaths.ClaudeProbeCwd, TimeSpan.FromSeconds(20), configDir), interval);
        using var timer = new PeriodicTimer(interval);
        Log.Info($"claude polling started: state={stateFile} every={minutes}m spawn={!_noClaudeSpawn} cli={_claudeCliFound}");
        try
        {
            do
            {
                if (_claudeLoggedOut)
                {
                    // Paused until Claude Code's state file changes (the user ran /login).
                    _stateFileChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await _stateFileChanged.Task.WaitAsync(ct);
                    Log.Info("claude state file changed; resuming polling");
                    _claudeLoggedOut = false;
                }

                if (_noClaudeSpawn)
                    await ReadCacheOnceAsync(stateFile);
                else if (!await PollOnceAsync(poller, stateFile, ct))
                    return;
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Error($"claude loop failed: {e}");
        }
    }

    private async Task ReadCacheOnceAsync(string stateFile)
    {
        var state = await Task.Run(() => ClaudeUsageCache.Read(stateFile));
        _claudeAccount = state.AccountUuid;
        Log.Info($"claude cache read (no spawn): loggedIn={state.AccountUuid is not null} snapshot={Describe(state.Cached)}");
        UpdateClaudeConnected();
        if (state.Cached is not null)
            ApplySnapshot(state.Cached);
    }

    /// <returns>False when polling must stop for this session.</returns>
    private async Task<bool> PollOnceAsync(ClaudeUsagePoller poller, string stateFile, CancellationToken ct)
    {
        var started = DateTimeOffset.Now;
        var report = await Task.Run(() => poller.PollAsync(started, ct), ct);
        var account = await Task.Run(() => ClaudeUsageCache.Read(stateFile).AccountUuid, ct);
        _claudeAccount = account;
        var outcome = report.Command?.Outcome.ToString() ?? "-";
        var seconds = (DateTimeOffset.Now - started).TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);
        Log.Info($"claude poll: decision={report.Decision} outcome={outcome} seconds={seconds} loggedIn={account is not null} snapshot={Describe(report.Snapshot)}");

        switch (report.Command?.Outcome)
        {
            case UsageCommandOutcome.LoggedOut:
                _claudeLoggedOut = true;
                Raise(Tracker.ReportLoggedOut(Provider.ClaudeCode));
                break;
            case UsageCommandOutcome.SentToModel:
                Log.Error($"claude /usage was sent to the model ({report.Command.Detail}); polling disabled for this session");
                _claudeDisabledForSession = true;
                UpdateClaudeConnected();
                Updated?.Invoke();
                return false;
            case UsageCommandOutcome.CliNotFound:
                _claudeCliFound = false;
                break;
        }

        if (report.Decision == PollDecision.NotLoggedIn && !_claudeLoggedOut)
        {
            _claudeLoggedOut = true;
            Raise(Tracker.ReportLoggedOut(Provider.ClaudeCode));
        }

        UpdateClaudeConnected();
        if (report.Snapshot is not null)
            ApplySnapshot(report.Snapshot);
        else
            Updated?.Invoke();
        return true;
    }

    private void UpdateClaudeConnected()
    {
        var polling = _settings.Current.Providers.ClaudeCode.Polling && !_claudeDisabledForSession;
        string? reason =
            !polling ? (_claudeDisabledForSession ? "polling disabled for this session (SentToModel)" : "Claude usage polling is off")
            : !_claudeCliFound ? "claude CLI not found"
            : _claudeAccount is null && !_claudeLoggedOut ? $"no oauthAccount in {_stateFile}"
            : null;
        _claudeConnected = reason is null;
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
        Raise(Tracker.Apply(snapshot, DateTimeOffset.Now));
        Updated?.Invoke();
    }

    private static string Describe(Snapshot? snapshot)
    {
        if (snapshot is null)
            return "none";
        var windows = string.Join(", ", snapshot.Windows.Select(w =>
            $"{w.Id} {w.UsedPercent.ToString("0.#", CultureInfo.InvariantCulture)}% resets {w.ResetsAt:yyyy-MM-dd HH:mm}"));
        return $"{snapshot.Source} observed {snapshot.ObservedAt:yyyy-MM-dd HH:mm:ss} [{windows}]";
    }

    public void Dispose()
    {
        _tick.Stop();
        _claudeLoop?.Cancel();
        _stateWatcher?.Dispose();
        _codex?.Dispose();
    }
}
