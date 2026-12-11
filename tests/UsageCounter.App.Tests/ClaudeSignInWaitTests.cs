using UsageCounter.App.Services;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Tests;

/// <summary>r5: while the CLI is signed out (or Unknown), watch for /login and poll as soon as it is seen.</summary>
public sealed class ClaudeSignInWaitTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 7, 10, 37, 0, TimeSpan.FromHours(8));
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qb-signin-" + Guid.NewGuid().ToString("N"));

    public ClaudeSignInWaitTests()
    {
        Directory.CreateDirectory(_dir);
        ClaudeUsagePoller.AcknowledgeSignOut();
    }

    public void Dispose()
    {
        ClaudeUsagePoller.AcknowledgeSignOut();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    /// <summary>A change-only signal: tests raise events, count disposals. It has no read API at all.</summary>
    private sealed class FakeSignal : IFileChangeSignal
    {
        public int Disposals;
        public event Action<string>? Changed;
        public void Raise(string source) => Changed?.Invoke(source);
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }

    /// <summary>
    /// Debounce and fallback delays the test releases by hand; any other wait (the interval, a gap) lasts
    /// until the loop is cancelled.
    /// </summary>
    private sealed class Delays
    {
        public readonly List<TimeSpan> Started = [];
        public readonly List<CancellationToken> FallbackTokens = [];
        private TaskCompletionSource _fallback = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _debounce = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Count(TimeSpan t) { lock (Started) return Started.Count(s => s == t); }

        public void FireFallback() { var f = _fallback; _fallback = new(TaskCreationOptions.RunContinuationsAsynchronously); f.SetResult(); }
        public void FireDebounce() { var d = _debounce; _debounce = new(TaskCreationOptions.RunContinuationsAsynchronously); d.SetResult(); }

        public Task Delay(TimeSpan t, CancellationToken ct)
        {
            lock (Started) Started.Add(t);
            if (t == ClaudePollLoop.SignInFallback)
            {
                lock (Started) FallbackTokens.Add(ct);
                return _fallback.Task.WaitAsync(ct);
            }
            if (t == ClaudePollLoop.SignInDebounce)
                return _debounce.Task.WaitAsync(ct);
            return Task.Delay(Timeout.Infinite, ct);
        }
    }

    private static PollReport SignedOutReport() => new(PollDecision.CliSignedOut, null, null, null, AuthState.SignedOut);
    private static PollReport OkReport() =>
        new(PollDecision.RanCommand, null, new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null), null,
            AuthState.SignedIn, AuthState.SignedIn);

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("condition not met");
            await Task.Delay(10);
        }
    }

    private sealed class Rig
    {
        public readonly Queue<PollReport> Reports = new();
        public readonly Queue<AuthState> Auth = new();
        public readonly List<FakeSignal> Signals = [];
        public readonly Delays Delays = new();
        public readonly List<string> Log = [];
        public int Polls;
        public int AuthChecks;
        public int SignedIn;
        public Func<CancellationToken, Task<AuthState>>? CheckAuth;
        public DateTimeOffset Now = T0;

        public FakeSignal Signal => Signals[^1];

        public ClaudePollLoop Loop()
        {
            var loop = new ClaudePollLoop(
                _ => { Interlocked.Increment(ref Polls); lock (Reports) return Task.FromResult(Reports.Count > 0 ? Reports.Dequeue() : OkReport()); },
                () => new ClaudeUsageCacheState("u1", null),
                Interval, () => Now, TimeSpan.FromMinutes(5), Delays.Delay,
                CheckAuth ?? (_ => { Interlocked.Increment(ref AuthChecks); lock (Auth) return Task.FromResult(Auth.Dequeue()); }),
                () => { var s = new FakeSignal(); lock (Signals) Signals.Add(s); return s; },
                m => { lock (Log) Log.Add(m); });
            loop.SignedIn += () => Interlocked.Increment(ref SignedIn);
            return loop;
        }
    }

    [Fact]
    public async Task Credentials_change_then_debounce_then_signed_in_polls_immediately()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        rig.Auth.Enqueue(AuthState.SignedIn);
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        rig.Signal.Raise("credentials");
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        Assert.Equal(0, rig.AuthChecks); // still debouncing
        rig.Delays.FireDebounce();
        await Until(() => Volatile.Read(ref rig.Polls) == 2);
        cts.Cancel();
        await run;

        Assert.Equal(1, rig.AuthChecks);
        Assert.Equal(1, rig.SignedIn);
        Assert.False(loop.WaitingForSignIn);
        Assert.Equal(1, rig.Signal.Disposals); // the state was left
        Assert.Contains(rig.Log, m => m.Contains("trigger=credentials") && m.Contains("auth=SignedIn"));
    }

    [Fact]
    public async Task Signed_out_check_keeps_waiting_without_a_poll()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        rig.Auth.Enqueue(AuthState.SignedOut);
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        rig.Signal.Raise("credentials");
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        rig.Delays.FireDebounce();
        await Until(() => Volatile.Read(ref rig.AuthChecks) == 1);
        await Task.Delay(150);
        Assert.Equal(1, rig.Polls);
        Assert.True(loop.WaitingForSignIn);
        Assert.Equal(0, rig.SignedIn);
        cts.Cancel();
        await run;
        Assert.Equal(1, rig.Signal.Disposals); // polling off (cancel) disposes the watchers
    }

    [Fact]
    public async Task Fallback_without_events_runs_a_check()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(new PollReport(PollDecision.AuthUnknown, null, null, null, AuthState.Unknown));
        rig.Auth.Enqueue(AuthState.Unknown);
        rig.Auth.Enqueue(AuthState.SignedIn);
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 1);
        rig.Delays.FireFallback();
        await Until(() => Volatile.Read(ref rig.AuthChecks) == 1 && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 2);
        Assert.Equal(1, rig.Polls);
        rig.Delays.FireFallback();
        await Until(() => Volatile.Read(ref rig.Polls) == 2);
        cts.Cancel();
        await run;
        Assert.Contains(rig.Log, m => m.Contains("trigger=fallback"));
        Assert.Equal(0, rig.Delays.Count(ClaudePollLoop.SignInDebounce));
    }

    [Fact]
    public async Task Triggers_during_an_in_flight_check_coalesce_into_one()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        var checkGate = new TaskCompletionSource<AuthState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inFlight = 0;
        var maxInFlight = 0;
        rig.CheckAuth = async _ =>
        {
            var n = Interlocked.Increment(ref inFlight);
            maxInFlight = Math.Max(maxInFlight, n);
            Interlocked.Increment(ref rig.AuthChecks);
            try { return rig.AuthChecks == 1 ? await checkGate.Task : AuthState.SignedOut; }
            finally { Interlocked.Decrement(ref inFlight); }
        };
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        rig.Signal.Raise("credentials");
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        rig.Delays.FireDebounce();
        await Until(() => Volatile.Read(ref rig.AuthChecks) == 1);
        for (var i = 0; i < 10; i++)
            rig.Signal.Raise(i % 2 == 0 ? "state" : "credentials");
        checkGate.SetResult(AuthState.SignedOut);
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 2);
        rig.Delays.FireDebounce();
        await Until(() => Volatile.Read(ref rig.AuthChecks) == 2);
        await Task.Delay(150);
        cts.Cancel();
        await run;

        Assert.Equal(2, rig.AuthChecks); // ten triggers during the first check gave one more check
        Assert.Equal(1, maxInFlight);
    }

    [Fact]
    public async Task Dispose_of_the_hub_cancel_disposes_watchers_and_the_pending_fallback()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        var loop = rig.Loop();
        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 1);
        cts.Cancel(); // UsageHub.Dispose / Reconfigure cancel the loop's token
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, rig.Signal.Disposals);
        Assert.True(rig.Delays.FallbackTokens.Single().IsCancellationRequested); // the pending fallback is gone too
        Assert.False(loop.WaitingForSignIn);
    }

    [Fact]
    public async Task Without_the_sign_in_wiring_a_signed_out_poll_waits_the_interval_as_before()
    {
        var waits = 0;
        using var cts = new CancellationTokenSource();
        var loop = new ClaudePollLoop(_ => Task.FromResult(SignedOutReport()), () => new ClaudeUsageCacheState("u1", null),
            Interval, () => T0, TimeSpan.FromMinutes(5), (t, ct) =>
            {
                Assert.Equal(Interval, t);
                if (Interlocked.Increment(ref waits) == 2)
                    cts.Cancel();
                return Task.CompletedTask;
            });
        await loop.RunAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, waits);
    }

    /// <summary>B4: the hub's existing state-file watcher forwards through StateFileChanged; that is a trigger too.</summary>
    [Fact]
    public async Task State_file_change_forwarded_by_the_hub_triggers_a_check()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        rig.Auth.Enqueue(AuthState.SignedIn);
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        loop.StateFileChanged();
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        rig.Delays.FireDebounce();
        await Until(() => Volatile.Read(ref rig.Polls) == 2);
        cts.Cancel();
        await run;
        Assert.Contains(rig.Log, m => m.Contains("trigger=state") && m.Contains("auth=SignedIn"));
    }

    /// <summary>B1: an answer other than SignedIn but different from the one that started the wait ends it with a normal poll.</summary>
    [Fact]
    public async Task A_different_answer_ends_the_wait_with_a_normal_poll_and_no_tight_loop()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        rig.Reports.Enqueue(new PollReport(PollDecision.AuthUnknown, null, null, null, AuthState.Unknown));
        rig.Auth.Enqueue(AuthState.SignedOut); // same as the entry: keep waiting
        rig.Auth.Enqueue(AuthState.Unknown);   // different: poll
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 1);
        rig.Delays.FireFallback();
        await Until(() => rig.AuthChecks == 1 && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 2);
        Assert.Equal(1, rig.Polls);
        rig.Delays.FireFallback();
        await Until(() => Volatile.Read(ref rig.Polls) == 2);
        // Back in the wait (entered on AuthUnknown), with a new watcher and a fresh fallback: no check yet.
        await Until(() => loop.WaitingForSignIn && rig.Signals.Count == 2 && rig.Delays.Count(ClaudePollLoop.SignInFallback) == 3);
        await Task.Delay(150);
        Assert.Equal(2, rig.AuthChecks);
        Assert.Equal(2, rig.Polls);
        Assert.Equal(0, rig.SignedIn);
        Assert.Equal(1, rig.Signals[0].Disposals);
        cts.Cancel();
        await run;
    }

    /// <summary>
    /// B1 with the real poller: entered on AuthUnknown with a leftover in-flight marker, the check says SignedOut.
    /// The normal poll's pre-check applies the marker rule: SignedOutDuringPoll, and the auto-disable runs.
    /// </summary>
    [Fact]
    public async Task Unknown_then_signed_out_with_a_marker_takes_the_auto_disable_path()
    {
        var stateFile = Path.Combine(_dir, ".claude.json");
        File.WriteAllText(stateFile, "{\"oauthAccount\": {\"accountUuid\": \"u1\"}}");
        var marker = Path.Combine(_dir, "claude-spawn-inflight");
        ClaudeSpawnMarker.Write(marker, T0.AddHours(-1));
        var auth = new Queue<AuthState>([AuthState.Unknown, AuthState.SignedOut, AuthState.SignedOut]);
        var poller = new ClaudeUsagePoller(stateFile,
            _ => throw new InvalidOperationException("no spawn in this test"),
            _ => { lock (auth) return Task.FromResult(auth.Dequeue()); },
            TimeSpan.FromMinutes(15), () => true, marker);
        var delays = new Delays();
        var settings = new AppSettings();
        settings.Providers.ClaudeCode.Polling = true;
        settings.Providers.ClaudeCode.PollingConsentAt = T0.AddDays(-1);
        var toast = new FakeToast();
        var loc = new UsageCounter.App.Localization.Loc();
        loc.SetLanguage("en");
        var reports = new List<PollReport>();
        var loop = new ClaudePollLoop(ct => poller.PollAsync(T0, ct), () => ClaudeUsageCache.Read(stateFile), Interval,
            () => T0, TimeSpan.FromMinutes(5), delays.Delay, poller.CheckAuthAsync, () => new FakeSignal());
        loop.Polled += (report, _, _) =>
        {
            lock (reports) reports.Add(report);
            ClaudePollingSafety.HandleSafety(report, cancelled: false, m => m(settings), toast, loc, _ => { });
        };

        var run = loop.RunAsync(CancellationToken.None);
        await Until(() => loop.WaitingForSignIn && delays.Count(ClaudePollLoop.SignInFallback) == 1);
        delays.FireFallback();
        await run.WaitAsync(TimeSpan.FromSeconds(5)); // SignedOutDuringPoll ends the loop

        Assert.Equal([PollDecision.AuthUnknown, PollDecision.CliSignedOut], reports.Select(r => r.Decision));
        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, reports[1].Command?.Outcome);
        Assert.False(settings.Providers.ClaudeCode.Polling);
        Assert.Null(settings.Providers.ClaudeCode.PollingConsentAt);
        Assert.Equal(1, toast.Shown);
    }

    /// <summary>B2: a sign-in after a long wait polls once, and the next poll is a full interval after that poll.</summary>
    [Fact]
    public async Task Sign_in_after_a_long_wait_polls_once_then_waits_a_full_interval()
    {
        var rig = new Rig();
        rig.Reports.Enqueue(SignedOutReport());
        rig.Auth.Enqueue(AuthState.SignedIn);
        var loop = rig.Loop();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        rig.Now = T0.AddHours(3); // much longer than an interval
        rig.Signal.Raise("credentials");
        await Until(() => rig.Delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        rig.Delays.FireDebounce();
        await Until(() => rig.Delays.Count(Interval) == 1);
        await Task.Delay(150);
        cts.Cancel();
        await run;

        Assert.Equal(2, rig.Polls); // the signed-out poll and the sign-in poll, no leftover tick
        Assert.Equal(1, rig.Delays.Count(Interval));
    }

    private sealed class FakeToast : IToastSink
    {
        public int Shown;
        public bool Show(string body) { Shown++; return true; }
    }

    // ---------------- the gated auth check ----------------

    [Fact]
    public async Task Auth_check_waits_for_the_spawn_gate()
    {
        var checks = 0;
        var poller = new ClaudeUsagePoller(Path.Combine(_dir, ".claude.json"),
            _ => throw new InvalidOperationException("no spawn in this test"),
            _ => { Interlocked.Increment(ref checks); return Task.FromResult(AuthState.SignedIn); },
            TimeSpan.FromMinutes(15), () => true);

        await ClaudeUsagePoller.SpawnGate.WaitAsync(); // a fake in-flight spawn holds the gate
        Task<AuthState> check;
        try
        {
            check = poller.CheckAuthAsync(CancellationToken.None);
            await Task.Delay(150);
            Assert.False(check.IsCompleted);
            Assert.Equal(0, checks);
        }
        finally
        {
            ClaudeUsagePoller.SpawnGate.Release();
        }
        Assert.Equal(AuthState.SignedIn, await check.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, checks);
    }

    [Fact]
    public void Credentials_path_follows_the_config_dir_override()
    {
        Assert.Equal(Path.Combine(@"D:\cfg", ".credentials.json"), ClaudePaths.CredentialsFile(@"D:\cfg"));
        Assert.EndsWith(".credentials.json", ClaudePaths.CredentialsFile());
    }

    /// <summary>
    /// The production signal is built from paths only and exposes nothing but <c>Changed</c> and
    /// <c>Dispose</c>: there is no member through which it could read the credentials file.
    /// </summary>
    [Fact]
    public void File_change_signal_has_no_read_surface()
    {
        // The interface's own members (Dispose comes from IDisposable).
        Assert.Equal(new HashSet<string> { "Changed", "add_Changed", "remove_Changed" },
            typeof(IFileChangeSignal).GetMembers().Select(m => m.Name).ToHashSet());
        Assert.Equal([typeof(IDisposable)], typeof(IFileChangeSignal).GetInterfaces());
        var publicSurface = typeof(FileChangeSignal).GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Where(m => m.DeclaringType == typeof(FileChangeSignal)).Select(m => m.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { ".ctor", "Changed", "Dispose", "add_Changed", "remove_Changed" }, publicSurface);
    }

    [Fact]
    public async Task Production_signal_reports_a_credentials_touch_without_opening_it()
    {
        var creds = Path.Combine(_dir, ".credentials.json");
        var state = Path.Combine(_dir, ".claude.json");
        var seen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var signal = new FileChangeSignal([(creds, "credentials"), (state, "state")]))
        {
            signal.Changed += s => seen.TrySetResult(s);
            await File.WriteAllTextAsync(creds, "{}"); // the test writes it; the signal never opens it
            Assert.Equal("credentials", await seen.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
    }

    // ---------------- hub notice ----------------

    [Fact]
    public void Signed_in_clears_the_sign_in_notice_only()
    {
        Assert.Null(ClaudeNoticeRules.OnSignedIn("ClaudeCliSignedOutNotice"));
        Assert.Null(ClaudeNoticeRules.OnSignedIn(null));
        Assert.Equal("ClaudePollingAutoDisabled", ClaudeNoticeRules.OnSignedIn("ClaudePollingAutoDisabled"));
    }

    // ---------------- demo: the real loop over the real poller, fakes for every process ----------------

    [Fact]
    public async Task Demo_signed_out_then_credentials_touched_then_signed_in_polls_once()
    {
        var stateFile = Path.Combine(_dir, ".claude.json");
        File.WriteAllText(stateFile, "{\"oauthAccount\": {\"accountUuid\": \"u1\"}}"); // no cache: a poll must spawn
        var auth = new Queue<AuthState>([AuthState.SignedOut, AuthState.SignedIn, AuthState.SignedIn, AuthState.SignedIn]);
        var spawns = 0;
        var poller = new ClaudeUsagePoller(stateFile,
            _ => { Interlocked.Increment(ref spawns); return Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)); },
            _ => { lock (auth) return Task.FromResult(auth.Dequeue()); },
            TimeSpan.FromMinutes(15), () => true);
        var log = new List<string>();
        void Write(string m) { lock (log) log.Add(m); }
        var delays = new Delays();
        FakeSignal? signal = null;
        string? notice = null;
        var loop = new ClaudePollLoop(ct => poller.PollAsync(T0, ct), () => ClaudeUsageCache.Read(stateFile), Interval,
            () => T0, TimeSpan.FromMinutes(5), delays.Delay, poller.CheckAuthAsync,
            () => signal = new FakeSignal(), Write);
        loop.Polled += (report, _, _) =>
        {
            notice = ClaudePollingSafety.NoticeKeyFor(report.Decision, report.Command?.Outcome);
            Write($"poll: decision={report.Decision} outcome={report.Command?.Outcome.ToString() ?? "-"} notice={notice ?? "-"}");
        };
        loop.SignedIn += () => { notice = ClaudeNoticeRules.OnSignedIn(notice); Write($"signed in: notice={notice ?? "-"}"); };

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.WaitingForSignIn);
        Assert.Equal("ClaudeCliSignedOutNotice", notice);
        signal!.Raise("credentials");
        await Until(() => delays.Count(ClaudePollLoop.SignInDebounce) == 1);
        delays.FireDebounce();
        await Until(() => Volatile.Read(ref spawns) == 1);
        await Until(() => { lock (log) return log.Count >= 6; });
        cts.Cancel();
        await run;

        foreach (var line in log)
            Console.WriteLine("[demo] " + line);
        Assert.Equal(
        [
            "poll: decision=CliSignedOut outcome=- notice=ClaudeCliSignedOutNotice",
            "waiting for sign-in: entered after CliSignedOut (watching credentials and state files, fallback every 60s)",
            "waiting for sign-in: trigger=credentials auth=SignedIn",
            "waiting for sign-in: left (signed in); polling now",
            "signed in: notice=-",
            "poll: decision=RanCommand outcome=Ok notice=-",
        ], log);
        Assert.Equal(1, signal.Disposals);
        Assert.Equal(1, spawns);
    }
}

public sealed class PollingConsentOnceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Dialog_is_needed_only_without_a_recorded_consent()
    {
        var s = new AppSettings();
        Assert.True(PollingConsent.NeedsDialog(s));
        s.Providers.ClaudeCode.PollingConsentAt = Now;
        Assert.False(PollingConsent.NeedsDialog(s));
    }

    [Fact]
    public void Turning_on_with_consent_enables_directly_without_the_dialog()
    {
        var s = new AppSettings();
        s.Providers.ClaudeCode.PollingConsentAt = Now.AddDays(-1);
        var dialogs = 0;
        PollingConsent.RequestOn(s, m => m(s), () => { dialogs++; return true; }, Now);
        Assert.Equal(0, dialogs);
        Assert.True(s.Providers.ClaudeCode.Polling);
        Assert.Equal(Now.AddDays(-1), s.Providers.ClaudeCode.PollingConsentAt); // the original consent stays
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Turning_on_without_consent_shows_the_dialog(bool accepted)
    {
        var s = new AppSettings();
        var dialogs = 0;
        PollingConsent.RequestOn(s, m => m(s), () => { dialogs++; return accepted; }, Now);
        Assert.Equal(1, dialogs);
        Assert.Equal(accepted, s.Providers.ClaudeCode.Polling);
        Assert.Equal(accepted ? Now : null, s.Providers.ClaudeCode.PollingConsentAt);
    }
}
