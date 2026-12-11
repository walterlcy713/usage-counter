using System.Globalization;
using System.Windows.Threading;
using UsageCounter.App.Localization;
using UsageCounter.Core.Antigravity;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Codex;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Services;

/// <summary>How the Claude notice changes when the polling configuration is re-evaluated.</summary>
public static class ClaudeNoticeRules
{
    /// <param name="allowed">Polling is on with consent.</param>
    /// <param name="markerBlocked">The in-flight marker check blocked polling this session.</param>
    public static string? OnConfigure(string? notice, bool allowed, bool markerBlocked) => (allowed, markerBlocked) switch
    {
        (true, true) => "ClaudePollingPausedNotice", // back after an off/on toggle while still blocked
        (false, _) when notice == "ClaudePollingPausedNotice" => null,
        _ => notice,
    };

    /// <summary>A waiting-for-sign-in check said SignedIn: the "run /login" notice goes, any other stays.</summary>
    public static string? OnSignedIn(string? notice) => notice == "ClaudeCliSignedOutNotice" ? null : notice;
}

/// <summary>What a Claude cache read does to the tracker.</summary>
public static class ClaudeCacheDecision
{
    /// <param name="previousAccount">The account known before this read; null when none was known yet.</param>
    /// <param name="shownObservedAt">The tracker's current Claude Snapshot time, before any forget.</param>
    /// <returns>
    /// Forget: a different account (or a logout) replaced a known one, so the old account's data goes.
    /// Apply: the cache (already matched to the account by <see cref="ClaudeUsageCache"/>) is newer than what
    /// is shown, or anything at all after a forget.
    /// </returns>
    public static (bool Forget, bool Apply) Decide(string? previousAccount, ClaudeUsageCacheState state, DateTimeOffset? shownObservedAt)
    {
        var forget = previousAccount is not null && previousAccount != state.AccountUuid;
        var apply = state.AccountUuid is not null && state.Cached is { } cached
            && (forget || shownObservedAt is not { } shown || cached.ObservedAt > shown);
        return (forget, apply);
    }
}

/// <summary>
/// Wires the Core sources to the <see cref="UsageTracker"/>: Codex via <see cref="CodexSource"/>; Claude via
/// Claude Code's cache, always (startup, watcher debounced 2 s, 5-minute fallback, off the UI thread), plus
/// <see cref="ClaudePollLoop"/> over <see cref="ClaudeUsagePoller"/> only while opt-in polling is on
/// (decision 020; <c>--no-claude-spawn</c> replaces the poll with a cache read). All tracker access
/// happens on the UI thread.
/// </summary>
public sealed class UsageHub : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsService _settings;
    private readonly bool _noClaudeSpawn;
    private readonly bool _noAgySpawn;
    private readonly DispatcherTimer _tick;

    private CodexSource? _codex;
    private string? _codexHome;
    private bool _codexConnected;

    private AntigravitySource? _antigravity;
    private (int PollMinutes, string? CliPath, string? Home)? _agyConfig;
    private bool _agyGeminiConnected;
    private bool _agyClaudeConnected;

    private CancellationTokenSource? _claudeCts;
    private ClaudePollLoop? _claudeLoop;
    private (bool Polling, int Minutes, string? ConfigDir)? _claudeConfig;
    private string? _stateFile;
    private FileSystemWatcher? _stateWatcher;
    private Timer? _cacheDebounce;
    private Timer? _cacheFallback;
    private int _cacheGeneration;
    private int _cacheStartupPending;
    private bool _cacheReadLogged;
    private bool _claudeConnected;
    private bool _claudeLoggedOut;
    private bool _claudeCliPaused;
    private string? _claudeAccount;
    private UsageCommandOutcome? _claudeLastOutcome;
    private readonly IToastSink _toast;
    private readonly string? _inflightMarker;
    private readonly InflightMarkerGate _markerGate;
    private bool _markerCheckLogged;
    private volatile bool _disposed;

    private static readonly TimeSpan CacheDebounce = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CacheFallbackEvery = TimeSpan.FromMinutes(5);

    private readonly Dictionary<Provider, string?> _notConnectedReason = [];

    /// <param name="toast">For the polling auto-disable toast, shown whatever <c>alerts.toast</c> says.</param>
    /// <param name="inflightMarker">The <c>claude-spawn-inflight</c> marker path (null disables it).</param>
    public UsageHub(Dispatcher dispatcher, SettingsService settings, bool noClaudeSpawn, IToastSink toast, string? inflightMarker, bool noAgySpawn = false)
    {
        _inflightMarker = inflightMarker;
        _markerGate = new InflightMarkerGate(inflightMarker,
            ct => ClaudePaths.FindCli() is { } cli
                ? ClaudeAuthStatus.CheckAsync(cli, settings.Current.Advanced.ClaudeConfigDir, ClaudeAuthStatus.DefaultTimeout, ct)
                : Task.FromResult(AuthState.Unknown),
            settings.Update, toast, Loc.Instance, Log.Error, Log.Warn);
        _dispatcher = dispatcher;
        _settings = settings;
        _noClaudeSpawn = noClaudeSpawn;
        _noAgySpawn = noAgySpawn;
        _toast = toast;
        Tracker = new UsageTracker(settings.Current.Alerts.ThresholdPercent);
        _tick = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
    }

    public UsageTracker Tracker { get; }

    /// <summary>Raised on the UI thread whenever the views may have changed.</summary>
    public event Action? Updated;

    /// <summary>Raised on the UI thread with each non-empty batch of tracker events (after Apply, Tick or ReportLoggedOut), before <see cref="Updated"/>.</summary>
    public event Action<IReadOnlyList<UsageEvent>>? EventsRaised;

    public bool IsConnected(Provider provider) => provider switch
    {
        Provider.ClaudeCode => _claudeConnected,
        Provider.Codex => _codexConnected,
        Provider.AntigravityGemini => _agyGeminiConnected,
        Provider.AntigravityClaude => _agyClaudeConnected,
        _ => false,
    };

    /// <summary>Connected but logged out (the Card shows the /login notice even without a Snapshot).</summary>
    public bool IsLoggedOut(Provider provider) => provider == Provider.ClaudeCode && _claudeConnected && _claudeLoggedOut;

    public void Start()
    {
        Reconfigure();
        _tick.Start();
    }

    /// <summary>The in-flight marker check finished (any thread): apply its notice and re-evaluate polling.</summary>
    private void OnMarkerResolved() => _dispatcher.BeginInvoke(() =>
    {
        if (_disposed)
            return;
        Log.Info($"claude-spawn-inflight check done: blocked={_markerGate.Blocked} " +
            $"markerRemoved={!ClaudeSpawnMarker.Exists(_inflightMarker)}");
        if (_markerGate.NoticeKey is { } notice)
            ClaudeNoticeKey = notice;
        Reconfigure();
    });

    /// <summary>Applies the current settings: Codex home, Claude polling, interval, config dir, threshold.</summary>
    public void Reconfigure()
    {
        var s = _settings.Current;
        Tracker.AlertThresholdPercent = s.Alerts.ThresholdPercent;
        ConfigureCodex(s);
        ConfigureClaude(s);
        ConfigureAntigravity(s);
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

    // ---------------- Antigravity ----------------

    private void ConfigureAntigravity(AppSettings s)
    {
        if (_noAgySpawn)
            return;

        var config = (PollMinutes: s.Advanced.AntigravityPollMinutes, CliPath: s.Advanced.AntigravityCliPath, Home: s.Advanced.AntigravityHome);
        if (_agyConfig == config && _antigravity is not null)
            return;

        _antigravity?.Dispose();
        _agyConfig = config;
        _agyGeminiConnected = false;
        _agyClaudeConnected = false;
        Tracker.Forget(Provider.AntigravityGemini);
        Tracker.Forget(Provider.AntigravityClaude);

        var home = AntigravityPaths.Home(config.Home);
        var interval = TimeSpan.FromMinutes(config.PollMinutes);
        _antigravity = new AntigravitySource(home, TimeProvider.System, interval, config.CliPath);
        _antigravity.Refreshed += result => _dispatcher.BeginInvoke(() => OnAntigravityRefreshed(result));
        _antigravity.RefreshFailed += e => Log.Warn($"antigravity refresh failed: {e.GetType().Name}: {e.Message}");
        _antigravity.Start();
        Log.Info($"antigravity source started: home={home} every={config.PollMinutes}m cli={AntigravityPaths.FindCli(config.CliPath) is not null}");
    }

    private void OnAntigravityRefreshed(AntigravityCommandResult result)
    {
        if (_disposed)
            return;

        if (result.Outcome == AntigravityCommandOutcome.Ok)
        {
            var seen = result.Snapshots.Select(s => s.Provider).ToHashSet();
            _agyGeminiConnected = seen.Contains(Provider.AntigravityGemini);
            _agyClaudeConnected = seen.Contains(Provider.AntigravityClaude);
            SetNotConnected(Provider.AntigravityGemini, _agyGeminiConnected ? null : "Gemini pool absent in agy usage");
            SetNotConnected(Provider.AntigravityClaude, _agyClaudeConnected ? null : "Claude pool absent in agy usage");
            if (!_agyGeminiConnected)
                Tracker.Forget(Provider.AntigravityGemini);
            if (!_agyClaudeConnected)
                Tracker.Forget(Provider.AntigravityClaude);

            foreach (var snapshot in result.Snapshots)
            {
                Log.Info($"antigravity snapshot ({snapshot.Provider}): {Describe(snapshot)}");
                ApplySnapshot(snapshot);
            }
            if (result.Snapshots.Count == 0)
                Updated?.Invoke();
            return;
        }

        if (result.Outcome == AntigravityCommandOutcome.LoggedOut)
        {
            if (_agyGeminiConnected)
                Emit(Tracker.ReportLoggedOut(Provider.AntigravityGemini));
            if (_agyClaudeConnected)
                Emit(Tracker.ReportLoggedOut(Provider.AntigravityClaude));
            Log.Warn($"antigravity usage: logged out ({result.Detail ?? "-"})");
            Updated?.Invoke();
            return;
        }

        if (result.Outcome == AntigravityCommandOutcome.CliNotFound)
        {
            SetNotConnected(Provider.AntigravityGemini, "agy CLI not found");
            SetNotConnected(Provider.AntigravityClaude, "agy CLI not found");
            return;
        }

        Log.Warn($"antigravity usage ({result.Outcome}): {result.Detail ?? "-"}");
    }

    // ---------------- Claude ----------------

    /// <summary>When the Claude Snapshot shown was observed; null when there is none.</summary>
    public DateTimeOffset? ClaudeObservedAt =>
        Tracker.Views(DateTimeOffset.Now, [Provider.ClaudeCode]).FirstOrDefault()?.ObservedAt;

    /// <summary>The polling notice for the Card (bubble-copy §4 key), or null.</summary>
    public string? ClaudeNoticeKey { get; private set; }

    private void ConfigureClaude(AppSettings s)
    {
        // Polling needs both the switch and a recorded consent (decision 020).
        // A leftover in-flight marker is resolved before the first poll, and only once polling is allowed:
        // with polling off no process runs at all, and the marker stays.
        var allowed = ClaudePollingSafety.PollingAllowed(s.Providers.ClaudeCode);
        var markerReady = !allowed || _markerGate.ReadyToPoll(OnMarkerResolved);
        if (allowed && !markerReady && !_markerGate.Blocked && !_markerCheckLogged)
        {
            _markerCheckLogged = true;
            Log.Info($"claude-spawn-inflight found ({_inflightMarker}); running claude auth status once before polling");
        }
        ClaudeNoticeKey = ClaudeNoticeRules.OnConfigure(ClaudeNoticeKey, allowed, _markerGate.Blocked);
        var config = (Polling: allowed && markerReady, s.Advanced.ClaudePollMinutes, s.Advanced.ClaudeConfigDir);
        if (_claudeConfig == config && !_claudeCliPaused)
            return;
        var wasPolling = _claudeConfig?.Polling == true;
        _claudeConfig = config;
        _claudeCliPaused = false;

        StopClaudeLoop();
        var stateFile = ClaudePaths.GlobalStateFile(config.ClaudeConfigDir);
        if (stateFile != _stateFile)
        {
            // A different Claude config: forget the old logout pause and its data.
            _claudeLoggedOut = false;
            _claudeAccount = null;
            if (_claudeLastOutcome != UsageCommandOutcome.SentToModel)
                _claudeLastOutcome = null;
            Tracker.Forget(Provider.ClaudeCode);
            _stateFile = stateFile;
            StartCacheSource(stateFile);
        }

        // Turning polling on clears every notice; turning it off keeps only the auto-disabled one.
        if (config.Polling && !wasPolling)
            ClaudeNoticeKey = null;
        else if (!config.Polling && ClaudeNoticeKey is not ("ClaudePollingAutoDisabled" or "ClaudePollingPausedNotice"))
            ClaudeNoticeKey = null;
        if (!config.Polling)
            _claudeLoggedOut = false;

        if (!config.Polling || _claudeLastOutcome == UsageCommandOutcome.SentToModel)
        {
            Log.Info(config.Polling
                ? "claude polling stays off for this session after an unexpected model call"
                : "claude usage polling is off: cache only, no process is spawned");
            if (_cacheReadLogged) // before the first cache read the account is simply not known yet
                UpdateClaudeConnected();
            return;
        }

        var interval = TimeSpan.FromMinutes(config.ClaudePollMinutes);
        var configDir = config.ClaudeConfigDir;
        var command = new ClaudeUsageCommand(AppPaths.ClaudeProbeCwd, TimeSpan.FromSeconds(20), configDir);
        var poller = new ClaudeUsagePoller(stateFile, command, interval, configDir, _inflightMarker);
        var cts = _claudeCts = new CancellationTokenSource();
        var loop = _claudeLoop = new ClaudePollLoop(
            ct => _noClaudeSpawn ? Task.Run(() => CacheOnly(stateFile), ct) : Task.Run(() => poller.PollAsync(DateTimeOffset.Now, ct), ct),
            () => ClaudeUsageCache.Read(stateFile),
            interval,
            () => DateTimeOffset.Now,
            ClaudePollLoop.MinGap(interval),
            (wait, ct) => Task.Delay(wait, ct),
            // Off the UI thread: FindCli and Process.Start run inside the check.
            _noClaudeSpawn ? null : ct => Task.Run(() => poller.CheckAuthAsync(ct), ct),
            // Only the credentials file: the state file already reaches the loop through StateFileChanged.
            () => new FileChangeSignal([(ClaudePaths.CredentialsFile(configDir), "credentials")]),
            Log.Info);
        loop.SignedIn += () =>
        {
            if (cts.IsCancellationRequested)
                return;
            ClaudeNoticeKey = ClaudeNoticeRules.OnSignedIn(ClaudeNoticeKey);
            Updated?.Invoke();
        };
        loop.Polled += (report, account, duration) =>
        {
            // The safety path runs even after a cancel or reconfigure; everything else is dropped then.
            var process = ClaudePollingSafety.HandleSafety(report, cts.IsCancellationRequested, _settings.Update, _toast, Loc.Instance, Log.Error);
            if (report.Command?.Outcome == UsageCommandOutcome.SignedOutDuringPoll)
            {
                ClaudeSpawnMarker.Delete(_inflightMarker); // the post-check result has been handled
                ClaudeUsagePoller.AcknowledgeSignOut();
            }
            if (!process)
            {
                if (report.Command?.Outcome == UsageCommandOutcome.SignedOutDuringPoll)
                {
                    ClaudeNoticeKey = "ClaudePollingAutoDisabled";
                    Updated?.Invoke();
                }
                return;
            }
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
        Log.Info($"claude polling started: state={stateFile} every={config.ClaudePollMinutes}m spawn={!_noClaudeSpawn} cli={ClaudePaths.FindCli() is not null}");
        _ = RunLoopAsync(loop, cts.Token);
    }

    private static async Task RunLoopAsync(ClaudePollLoop loop, CancellationToken ct)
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

    /// <summary><c>--no-claude-spawn</c>: Claude Code's cache stands in for a poll.</summary>
    private static PollReport CacheOnly(string stateFile)
    {
        var state = ClaudeUsageCache.TryRead(stateFile);
        if (state is null)
            return new PollReport(PollDecision.StateUnreadable, null, null, null);
        return state.AccountUuid is null
            ? new PollReport(PollDecision.NotLoggedIn, null, null, null)
            : new PollReport(PollDecision.UsedCache, DateTimeOffset.Now - state.Cached?.ObservedAt, null, state.Cached);
    }

    private void StopClaudeLoop()
    {
        _claudeCts?.Cancel();
        _claudeCts?.Dispose();
        _claudeCts = null;
        _claudeLoop = null;
    }

    // ---- the cache source (always on): startup, state-file watcher (debounced 2 s), 5-minute fallback ----

    private void StartCacheSource(string stateFile)
    {
        StopCacheSource();
        var generation = ++_cacheGeneration;
        _cacheDebounce = new Timer(_ => ReadCache(stateFile, generation, "change"));
        // The first tick is the startup read; then every 5 minutes as a fallback for missed watcher events.
        _cacheStartupPending = 1;
        _cacheFallback = new Timer(_ => ReadCache(stateFile, generation,
            Interlocked.Exchange(ref _cacheStartupPending, 0) == 1 ? "startup" : "fallback"), null, TimeSpan.Zero, CacheFallbackEvery);

        var dir = Path.GetDirectoryName(stateFile);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return;
        try
        {
            _stateWatcher = new FileSystemWatcher(dir, Path.GetFileName(stateFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            var debounce = _cacheDebounce;
            void OnChange()
            {
                try { debounce.Change(CacheDebounce, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { }
                _claudeLoop?.StateFileChanged();
            }
            _stateWatcher.Changed += (_, _) => OnChange();
            _stateWatcher.Created += (_, _) => OnChange();
            _stateWatcher.Renamed += (_, _) => OnChange();
            _stateWatcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            Log.Warn($"cannot watch {stateFile}: {e.Message}");
        }
    }

    private void StopCacheSource()
    {
        _stateWatcher?.Dispose();
        _stateWatcher = null;
        _cacheDebounce?.Dispose();
        _cacheDebounce = null;
        _cacheFallback?.Dispose();
        _cacheFallback = null;
    }

    /// <summary>Runs on a pool thread (timer callback); the result is applied on the UI thread.</summary>
    private void ReadCache(string stateFile, int generation, string why)
    {
        // A timer callback on a pool thread: nothing may escape it.
        try
        {
            ReadCacheCore(stateFile, generation, why);
        }
        catch (Exception e)
        {
            Log.Warn($"claude cache read ({why}) failed: {e.GetType().Name}: {e.Message}");
        }
    }

    private void ReadCacheCore(string stateFile, int generation, string why)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var state = ClaudeUsageCache.TryRead(stateFile);
        stopwatch.Stop();
        _dispatcher.BeginInvoke(() =>
        {
            if (generation == _cacheGeneration && !_disposed)
                OnClaudeCacheRead(state, why, stopwatch.Elapsed);
        });
    }

    private void OnClaudeCacheRead(ClaudeUsageCacheState? state, string why, TimeSpan duration)
    {
        var seconds = duration.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);
        if (state is null)
        {
            Log.Debug($"claude cache read ({why}): unreadable right now, seconds={seconds}");
            return;
        }

        var accountChanged = state.AccountUuid != _claudeAccount;
        var (forget, apply) = ClaudeCacheDecision.Decide(_claudeAccount, state, ClaudeObservedAt);
        if (forget)
        {
            Log.Info("claude account changed; forgetting the previous account's usage");
            Tracker.Forget(Provider.ClaudeCode);
        }
        _claudeAccount = state.AccountUuid;
        UpdateClaudeConnected();
        // Claude Code rewrites its state file often; only reads that change something are logged at INFO.
        var message = $"claude cache read ({why}): decision={(apply ? "applied" : "unchanged")} seconds={seconds} " +
            $"loggedIn={state.AccountUuid is not null} snapshot={Describe(state.Cached)}";
        if (apply || accountChanged || why == "startup" || !_cacheReadLogged)
            Log.Info(message);
        else
            Log.Debug(message);
        _cacheReadLogged = true;

        if (apply)
            ApplySnapshot(state.Cached!);
        else
            Updated?.Invoke();
    }

    private void OnClaudePolled(PollReport report, string? account, TimeSpan duration)
    {
        var outcome = report.Command?.Outcome;
        Log.Info($"claude poll: decision={report.Decision} outcome={outcome?.ToString() ?? "-"} " +
            $"auth={report.AuthBefore?.ToString() ?? "-"}->{report.AuthAfter?.ToString() ?? "-"} " +
            $"seconds={duration.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture)} " +
            $"loggedIn={account is not null} snapshot={Describe(report.Snapshot)}");

        if (account is not null && _claudeAccount is not null && account != _claudeAccount)
        {
            Log.Info("claude account changed; forgetting the previous account's usage");
            Tracker.Forget(Provider.ClaudeCode);
        }
        // A null account from an unreadable state file is not a logout; only NotLoggedIn says that.
        if (account is not null || report.Decision == PollDecision.NotLoggedIn)
            _claudeAccount = account;
        if (outcome is { } o)
            _claudeLastOutcome = o;
        if (report.Decision != PollDecision.StateUnreadable)
            ClaudeNoticeKey = ClaudePollingSafety.NoticeKeyFor(report.Decision, outcome);

        switch (report.Decision, outcome)
        {
            case (_, UsageCommandOutcome.SignedOutDuringPoll):
                break; // already logged (ERROR) and auto-disabled by ClaudePollingSafety.HandleSafety
            case (PollDecision.CliSignedOut, _):
                Log.Warn("claude auth status: the CLI is not signed in; /usage not run; waiting for a sign-in");
                break;
            case (PollDecision.StateUnreadable, _):
                Log.Warn("claude state file unreadable at poll time (half-written?); this interval skipped, nothing spawned");
                break;
            case (PollDecision.AuthUnknown, _):
                Log.Warn("claude auth status: no answer (timeout or unreadable); /usage not run; checking again on a sign-in or within 60 s");
                break;
            case (_, UsageCommandOutcome.LoggedOut):
                _claudeLoggedOut = true;
                Emit(Tracker.ReportLoggedOut(Provider.ClaudeCode));
                Log.Info("claude logged out; polling paused until Claude Code's state file changes");
                break;
            case (_, UsageCommandOutcome.SentToModel):
                Log.Error($"claude /usage was sent to the model ({report.Command!.Detail}); polling disabled for this session");
                break;
            case (_, UsageCommandOutcome.CliNotFound):
                _claudeCliPaused = true;
                Log.Warn("claude CLI not found; polling paused until settings change (the cache source keeps working)");
                break;
            case (_, not null):
                _claudeLoggedOut = false;
                break;
        }
        if (report.Decision == PollDecision.NotLoggedIn)
            _claudeLoggedOut = false;

        UpdateClaudeConnected();
        if (report.Snapshot is { } snapshot && _claudeConnected
            && (ClaudeObservedAt is not { } shown || snapshot.ObservedAt > shown))
            ApplySnapshot(snapshot);
        else
            Updated?.Invoke();
    }

    private void UpdateClaudeConnected()
    {
        var (connected, reason) = ClaudeConnection.Decide(_claudeAccount);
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
        _disposed = true;
        _tick.Stop();
        StopClaudeLoop();
        StopCacheSource();
        _codex?.Dispose();
        _antigravity?.Dispose();
    }
}
