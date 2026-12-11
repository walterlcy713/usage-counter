using UsageCounter.Core.Claude;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Tests;

/// <summary>Decision 020: the auth pre-check and post-check around a spawn, and the cache-only read.</summary>
public sealed class ClaudeSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "usagecounter-tests", Guid.NewGuid().ToString("N"));
    private string StateFile => Path.Combine(_dir, ".claude.json");
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.FromHours(8));

    public ClaudeSafetyTests()
    {
        Directory.CreateDirectory(_dir);
        ClaudeUsagePoller.AcknowledgeSignOut(); // the sign-out flag is static: no state leaks between tests
    }

    public void Dispose()
    {
        ClaudeUsagePoller.AcknowledgeSignOut();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private void WriteState(DateTimeOffset? fetchedAt, string account = "u1")
    {
        var cache = fetchedAt is { } at
            ? ", \"cachedUsageUtilization\": {\"accountUuid\": \"" + account + "\", \"fetchedAtMs\": " + at.ToUnixTimeMilliseconds()
                + ", \"utilization\": {\"five_hour\": {\"utilization\": 7}}}"
            : "";
        File.WriteAllText(StateFile, "{\"oauthAccount\": {\"accountUuid\": \"" + account + "\"}" + cache + "}");
    }

    // ---------------- auth status parsing ----------------

    [Theory]
    [InlineData(0, """{"loggedIn": true, "authMethod": "claude.ai"}""", AuthState.SignedIn)]
    [InlineData(1, """{"loggedIn": false, "authMethod": "none"}""", AuthState.SignedOut)]
    [InlineData(0, """{"loggedIn": false}""", AuthState.SignedOut)]
    [InlineData(0, "garbage", AuthState.Unknown)]
    [InlineData(0, "", AuthState.Unknown)]
    [InlineData(0, """{"loggedIn": "yes"}""", AuthState.Unknown)]
    [InlineData(0, """[true]""", AuthState.Unknown)]
    [InlineData(2, "crashed", AuthState.Unknown)]
    [InlineData(1, """{"loggedIn": true}""", AuthState.Unknown)]
    public void Auth_status_output_is_parsed(int exitCode, string stdout, AuthState expected) =>
        Assert.Equal(expected, ClaudeAuthStatus.Parse(exitCode, stdout));

    [Fact]
    public async Task Auth_status_timeout_and_missing_cli_are_unknown()
    {
        Assert.Equal(AuthState.Unknown, ClaudeAuthStatus.Parse(null, """{"loggedIn": true}"""));
        var missing = Path.Combine(_dir, "no-such-claude.exe");
        Assert.Equal(AuthState.Unknown,
            await ClaudeAuthStatus.CheckAsync(missing, null, TimeSpan.FromSeconds(1), CancellationToken.None));
    }

    // ---------------- poller ----------------

    private sealed class Fakes
    {
        public int Spawns;
        public int AuthChecks;
        public Queue<AuthState> Auth = new();
        public UsageCommandResult Result = new(UsageCommandOutcome.Ok, 0, TimeSpan.FromSeconds(1),
            [new Window("five_hour", 9, null, 300)], null);
        public Action? DuringSpawn;
        public bool CliAvailable = true;

        public ClaudeUsagePoller Poller(string stateFile) => new(stateFile,
            _ => { Spawns++; DuringSpawn?.Invoke(); return Task.FromResult(Result); },
            _ => { AuthChecks++; return Task.FromResult(Auth.Dequeue()); },
            TimeSpan.FromMinutes(15),
            () => CliAvailable);
    }

    [Fact]
    public async Task Signed_out_pre_check_does_not_spawn()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.SignedOut]) };

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.CliSignedOut, report.Decision);
        Assert.Equal(0, fakes.Spawns);
        Assert.Null(report.Command);
        Assert.Equal(AuthState.SignedOut, report.AuthBefore);
    }

    [Fact]
    public async Task Unknown_pre_check_does_not_spawn()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.Unknown]) };

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.AuthUnknown, report.Decision);
        Assert.Equal(0, fakes.Spawns);
    }

    [Fact]
    public async Task Fresh_cache_needs_no_auth_check()
    {
        WriteState(Now.AddMinutes(-3));
        var fakes = new Fakes();

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.UsedCache, report.Decision);
        Assert.Equal(0, fakes.AuthChecks);
        Assert.Equal(0, fakes.Spawns);
    }

    [Fact]
    public async Task Missing_cli_reports_cli_not_found_without_auth_check_or_spawn()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { CliAvailable = false };

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(UsageCommandOutcome.CliNotFound, report.Command?.Outcome);
        Assert.Equal(0, fakes.AuthChecks);
        Assert.Equal(0, fakes.Spawns);
    }

    [Fact]
    public async Task Signed_in_both_times_runs_the_command()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.SignedIn, AuthState.SignedIn]) };

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.RanCommand, report.Decision);
        Assert.Equal(UsageCommandOutcome.Ok, report.Command?.Outcome);
        Assert.Equal(1, fakes.Spawns);
        Assert.Equal(2, fakes.AuthChecks);
        Assert.Equal((AuthState.SignedIn, AuthState.SignedIn), (report.AuthBefore, report.AuthAfter));
    }

    [Fact]
    public async Task Signed_out_by_the_spawn_is_reported_and_keeps_the_snapshot()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.SignedIn, AuthState.SignedOut]) };
        fakes.DuringSpawn = () => WriteState(Now.AddSeconds(-2));

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, report.Command?.Outcome);
        Assert.NotNull(report.Snapshot);
        Assert.Equal(Now.AddSeconds(-2).ToUnixTimeMilliseconds(), report.Snapshot!.ObservedAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Unknown_post_check_is_not_a_sign_out()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.SignedIn, AuthState.Unknown]) };

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(UsageCommandOutcome.Ok, report.Command?.Outcome);
    }

    [Fact]
    public async Task Unreadable_state_file_after_the_spawn_still_runs_the_post_check()
    {
        WriteState(Now.AddHours(-5));
        var fakes = new Fakes { Auth = new([AuthState.SignedIn, AuthState.SignedOut]) };
        fakes.DuringSpawn = () => File.WriteAllText(StateFile, """{"oauthAccount": {"accountUu""");

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(2, fakes.AuthChecks);
        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, report.Command?.Outcome);
    }

    [Fact]
    public async Task Cancel_during_the_spawn_still_runs_the_post_check_and_reports()
    {
        WriteState(Now.AddHours(-5));
        using var cts = new CancellationTokenSource();
        var authTokens = new List<CancellationToken>();
        var auth = new Queue<AuthState>([AuthState.SignedIn, AuthState.SignedOut]);
        var poller = new ClaudeUsagePoller(StateFile,
            ct =>
            {
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.FromResult<UsageCommandResult>(null!);
            },
            ct => { authTokens.Add(ct); return Task.FromResult(auth.Dequeue()); },
            TimeSpan.FromMinutes(15),
            () => true);

        var report = await poller.PollAsync(Now, cts.Token);

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, report.Command?.Outcome);
        Assert.Equal(2, authTokens.Count);
        Assert.False(authTokens[1].CanBeCanceled);
    }

    [Fact]
    public async Task Cancel_before_the_spawn_prevents_it()
    {
        WriteState(Now.AddHours(-5));
        using var cts = new CancellationTokenSource();
        var spawns = 0;
        var poller = new ClaudeUsagePoller(StateFile,
            _ => { spawns++; return Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)); },
            _ => { cts.Cancel(); return Task.FromResult(AuthState.SignedIn); },
            TimeSpan.FromMinutes(15),
            () => true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => poller.PollAsync(Now, cts.Token));
        Assert.Equal(0, spawns);
    }

    // ---------------- loop-back 2 ----------------

    [Fact]
    public async Task Spawns_never_overlap_and_a_waiting_poll_uses_the_refreshed_cache()
    {
        WriteState(Now.AddHours(-5));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstSpawns = 0;
        var secondSpawns = 0;
        var ok = new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null);
        var first = new ClaudeUsagePoller(StateFile,
            async _ => { firstSpawns++; started.SetResult(); await release.Task; return ok; },
            _ => Task.FromResult(AuthState.SignedIn), TimeSpan.FromMinutes(15), () => true);
        var second = new ClaudeUsagePoller(StateFile,
            _ => { secondSpawns++; return Task.FromResult(ok); },
            _ => Task.FromResult(AuthState.SignedIn), TimeSpan.FromMinutes(15), () => true);

        var firstPoll = first.PollAsync(Now, CancellationToken.None);
        PollReport report;
        // The gate is static: release the first spawn even when an assertion fails, so no later test hangs.
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var secondPoll = second.PollAsync(Now, CancellationToken.None);
            await Task.Delay(100);
            Assert.False(secondPoll.IsCompleted);
            Assert.Equal(0, secondSpawns);

            WriteState(Now.AddSeconds(-1)); // the first spawn refreshed Claude Code's cache
            release.TrySetResult();
            await firstPoll.WaitAsync(TimeSpan.FromSeconds(5));
            report = await secondPoll.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            release.TrySetResult();
        }

        Assert.Equal(PollDecision.UsedCache, report.Decision);
        Assert.Equal((1, 0), (firstSpawns, secondSpawns));
    }

    [Fact]
    public async Task A_cancelled_gate_waiter_does_not_spawn()
    {
        WriteState(Now.AddHours(-5));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ok = new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null);
        var first = new ClaudeUsagePoller(StateFile,
            async _ => { started.SetResult(); await release.Task; return ok; },
            _ => Task.FromResult(AuthState.SignedIn), TimeSpan.FromMinutes(15), () => true);
        var secondSpawns = 0;
        var second = new ClaudeUsagePoller(StateFile,
            _ => { secondSpawns++; return Task.FromResult(ok); },
            _ => Task.FromResult(AuthState.SignedIn), TimeSpan.FromMinutes(15), () => true);

        var firstPoll = first.PollAsync(Now, CancellationToken.None);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var cts = new CancellationTokenSource();
            var secondPoll = second.PollAsync(Now, cts.Token);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondPoll);
        }
        finally
        {
            release.TrySetResult(); // never leave the static gate held
        }
        await firstPoll.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, secondSpawns);
    }

    [Theory]
    [InlineData("99999999999999999")]
    [InlineData("-99999999999999999")]
    public void Out_of_range_fetched_at_gives_no_snapshot_and_keeps_the_account(string ms)
    {
        File.WriteAllText(StateFile, "{\"oauthAccount\": {\"accountUuid\": \"u1\"}, \"cachedUsageUtilization\": {\"accountUuid\": \"u1\", \"fetchedAtMs\": "
            + ms + ", \"utilization\": {\"five_hour\": {\"utilization\": 7}}}}");

        var state = ClaudeUsageCache.TryRead(StateFile);

        Assert.Equal("u1", state!.AccountUuid);
        Assert.Null(state.Cached);
    }

    [Fact]
    public async Task Unreadable_state_at_the_start_skips_the_interval()
    {
        File.WriteAllText(StateFile, """{"oauthAccount": {"accountUu""");
        var fakes = new Fakes();

        var report = await fakes.Poller(StateFile).PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.StateUnreadable, report.Decision);
        Assert.Equal((0, 0), (fakes.Spawns, fakes.AuthChecks));
    }

    [Fact]
    public async Task Inflight_marker_is_written_before_the_spawn_and_removed_after_a_safe_post_check()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, "claude-spawn-inflight");
        var seenDuringSpawn = false;
        var poller = new ClaudeUsagePoller(StateFile,
            _ => { seenDuringSpawn = File.Exists(marker); return Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)); },
            _ => Task.FromResult(AuthState.SignedIn), TimeSpan.FromMinutes(15), () => true, marker);

        await poller.PollAsync(Now, CancellationToken.None);

        Assert.True(seenDuringSpawn);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task Signed_out_pre_check_with_a_leftover_marker_counts_as_signed_out_during_poll()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, ClaudeSpawnMarker.FileName);
        File.WriteAllText(marker, "2026-10-07T11:00:00+08:00");
        var spawns = 0;
        var poller = new ClaudeUsagePoller(StateFile,
            _ => { spawns++; return Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)); },
            _ => Task.FromResult(AuthState.SignedOut), TimeSpan.FromMinutes(15), () => true, marker);

        var report = await poller.PollAsync(Now, CancellationToken.None);

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, report.Command?.Outcome);
        Assert.Equal(0, spawns);
        Assert.True(File.Exists(marker)); // the handler deletes it after the auto-disable
    }

    [Fact]
    public async Task Signed_out_pre_check_without_a_marker_is_just_a_notice()
    {
        WriteState(Now.AddHours(-5));
        var poller = new ClaudeUsagePoller(StateFile,
            _ => Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)),
            _ => Task.FromResult(AuthState.SignedOut), TimeSpan.FromMinutes(15), () => true, Path.Combine(_dir, ClaudeSpawnMarker.FileName));

        var report = await poller.PollAsync(Now, CancellationToken.None);

        Assert.Equal(PollDecision.CliSignedOut, report.Decision);
        Assert.Null(report.Command);
    }

    [Fact]
    public async Task A_waiting_poll_after_a_sign_out_reports_a_plain_cli_signed_out()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, ClaudeSpawnMarker.FileName);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ok = new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null);
        var firstAuth = new Queue<AuthState>([AuthState.SignedIn, AuthState.SignedOut]);
        var first = new ClaudeUsagePoller(StateFile,
            async _ => { started.SetResult(); await release.Task; return ok; },
            _ => Task.FromResult(firstAuth.Dequeue()), TimeSpan.FromMinutes(15), () => true, marker);
        var second = new ClaudeUsagePoller(StateFile,
            _ => Task.FromResult(ok),
            _ => Task.FromResult(AuthState.SignedOut), TimeSpan.FromMinutes(15), () => true, marker);

        var firstPoll = first.PollAsync(Now, CancellationToken.None);
        PollReport a, b;
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var secondPoll = second.PollAsync(Now, CancellationToken.None);
            release.TrySetResult();
            a = await firstPoll.WaitAsync(TimeSpan.FromSeconds(5));
            b = await secondPoll.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            release.TrySetResult(); // never leave the static gate held
        }

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, a.Command?.Outcome);
        Assert.True(File.Exists(marker)); // still there when the second poll ran: the flag, not the marker, decided
        Assert.Equal(PollDecision.CliSignedOut, b.Decision);
        Assert.Null(b.Command);
    }

    [Fact]
    public async Task Two_signed_out_pre_checks_with_a_marker_report_the_sign_out_once()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, ClaudeSpawnMarker.FileName);
        File.WriteAllText(marker, "2026-10-07T11:00:00+08:00");
        var ok = new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null);
        ClaudeUsagePoller Make() => new(StateFile, _ => Task.FromResult(ok), _ => Task.FromResult(AuthState.SignedOut),
            TimeSpan.FromMinutes(15), () => true, marker);

        var reports = await Task.WhenAll(Make().PollAsync(Now, CancellationToken.None), Make().PollAsync(Now, CancellationToken.None));

        Assert.Single(reports, r => r.Command?.Outcome == UsageCommandOutcome.SignedOutDuringPoll);
        Assert.Single(reports, r => r.Decision == PollDecision.CliSignedOut && r.Command is null);
    }

    [Fact]
    public async Task After_acknowledging_a_sign_out_a_new_marker_counts_again()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, ClaudeSpawnMarker.FileName);
        var auth = new Queue<AuthState>([AuthState.SignedIn, AuthState.SignedOut]);
        var ok = new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null);
        var first = new ClaudeUsagePoller(StateFile, _ => Task.FromResult(ok), _ => Task.FromResult(auth.Dequeue()),
            TimeSpan.FromMinutes(15), () => true, marker);
        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, (await first.PollAsync(Now, CancellationToken.None)).Command?.Outcome);

        // The hub handled it: marker deleted and the sign-out acknowledged.
        ClaudeSpawnMarker.Delete(marker);
        ClaudeUsagePoller.AcknowledgeSignOut();

        File.WriteAllText(marker, "2026-10-07T13:00:00+08:00"); // a later spawn left a new marker
        var later = new ClaudeUsagePoller(StateFile, _ => Task.FromResult(ok), _ => Task.FromResult(AuthState.SignedOut),
            TimeSpan.FromMinutes(15), () => true, marker);

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, (await later.PollAsync(Now, CancellationToken.None)).Command?.Outcome);
    }

    [Fact]
    public async Task Inflight_marker_is_kept_for_the_handler_after_a_sign_out()
    {
        WriteState(Now.AddHours(-5));
        var marker = Path.Combine(_dir, "claude-spawn-inflight");
        var auth = new Queue<AuthState>([AuthState.SignedIn, AuthState.SignedOut]);
        var poller = new ClaudeUsagePoller(StateFile,
            _ => Task.FromResult(new UsageCommandResult(UsageCommandOutcome.Ok, 0, TimeSpan.Zero, [], null)),
            _ => Task.FromResult(auth.Dequeue()), TimeSpan.FromMinutes(15), () => true, marker);

        var report = await poller.PollAsync(Now, CancellationToken.None);

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, report.Command?.Outcome);
        Assert.True(File.Exists(marker)); // the hub deletes it after HandleSafety
    }

    // ---------------- cache-only read ----------------

    [Fact]
    public void Cache_only_read_returns_a_snapshot_of_any_age()
    {
        var old = Now.AddDays(-40);
        WriteState(old);

        var state = ClaudeUsageCache.TryRead(StateFile);

        Assert.Equal("u1", state!.AccountUuid);
        Assert.Equal(old.ToUnixTimeMilliseconds(), state.Cached!.ObservedAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void Cache_only_read_of_a_half_written_file_is_null()
    {
        File.WriteAllText(StateFile, """{"oauthAccount": {"accountUu""");
        Assert.Null(ClaudeUsageCache.TryRead(StateFile));
    }

    [Fact]
    public void Cache_only_read_without_cache_keeps_the_account()
    {
        WriteState(null);
        var state = ClaudeUsageCache.TryRead(StateFile)!;
        Assert.Equal("u1", state.AccountUuid);
        Assert.Null(state.Cached);
    }
}
