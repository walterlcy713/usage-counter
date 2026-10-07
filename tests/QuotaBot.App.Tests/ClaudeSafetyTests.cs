using QuotaBot.App.Localization;
using QuotaBot.App.Presentation;
using QuotaBot.App.Services;
using QuotaBot.Core.Claude;
using QuotaBot.Core.Settings;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Tests;

/// <summary>Decision 020 in the App: Connected, reminders, consent, auto-disable and the Claude hint in the views.</summary>
public sealed class ClaudeSafetyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.FromHours(8));

    private static Loc MakeLoc(string language)
    {
        var loc = new Loc();
        loc.SetLanguage(language);
        return loc;
    }

    private static readonly Loc En = MakeLoc("en");

    private sealed class Store
    {
        public AppSettings Settings = new();
        public int Updates;

        public void Update(Action<AppSettings> mutate)
        {
            Updates++;
            mutate(Settings);
        }
    }

    // ---------------- Connected ----------------

    [Fact]
    public void Account_present_is_connected_whatever_polling_and_the_cli()
    {
        Assert.Equal((true, null), ClaudeConnection.Decide("u1"));
        Assert.Equal((false, "not logged in"), ClaudeConnection.Decide(null));
    }

    // ---------------- reminders ----------------

    [Theory]
    [InlineData(false, 61, true)]
    [InlineData(false, 60, false)]
    [InlineData(false, 5, false)]
    [InlineData(true, 300, false)]
    public void Reminder_needs_polling_off_and_a_snapshot_older_than_60_minutes(bool polling, int ageMinutes, bool expected)
    {
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = polling;
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => Now);

        Assert.Equal(expected, reminders.Active(Now.AddMinutes(-ageMinutes)));
    }

    [Fact]
    public void Reminder_is_active_without_a_snapshot_only_while_polling_is_off()
    {
        var store = new Store();
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => Now);
        Assert.True(reminders.Active(null));
        store.Settings.Providers.ClaudeCode.Polling = true;
        Assert.False(reminders.Active(null));
    }

    [Fact]
    public void Robot_hint_is_taken_at_most_once_per_24_hours_and_persisted()
    {
        var store = new Store();
        var now = Now;
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => now);
        var stale = Now.AddHours(-5);

        Assert.True(reminders.TryTakeRobotHint(stale));
        Assert.Equal(Now, store.Settings.Hints.LastPollingHintAt);
        Assert.False(reminders.TryTakeRobotHint(stale));
        now = Now.AddHours(23).AddMinutes(59);
        Assert.False(reminders.TryTakeRobotHint(stale));

        // A restart reads the persisted time, so it still waits.
        var restarted = new ClaudeReminders(() => store.Settings, store.Update, () => now);
        Assert.False(restarted.TryTakeRobotHint(stale));

        now = Now.AddHours(24);
        Assert.True(restarted.TryTakeRobotHint(stale));
        Assert.Equal(now, store.Settings.Hints.LastPollingHintAt);
        Assert.Equal(2, store.Updates);
    }

    [Fact]
    public void Robot_hint_is_not_taken_when_the_reminder_is_inactive()
    {
        var store = new Store();
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => Now);
        Assert.False(reminders.TryTakeRobotHint(Now.AddMinutes(-10)));
        store.Settings.Providers.ClaudeCode.Polling = true;
        Assert.False(reminders.TryTakeRobotHint(null));
        Assert.Equal(0, store.Updates);
    }

    [Fact]
    public void Intro_is_taken_once_and_only_when_claude_is_connected()
    {
        var store = new Store();
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => Now);

        Assert.False(reminders.TryTakeIntro(claudeConnected: false, Now.AddHours(-5)));
        Assert.True(reminders.TryTakeIntro(claudeConnected: true, Now.AddHours(-5)));
        Assert.True(store.Settings.Hints.PollingIntroShown);
        Assert.False(reminders.TryTakeIntro(claudeConnected: true, null));
        Assert.Equal(1, store.Updates);
    }

    [Fact]
    public void Intro_waits_while_the_cache_is_fresh_or_polling_is_on()
    {
        var store = new Store();
        var reminders = new ClaudeReminders(() => store.Settings, store.Update, () => Now);

        Assert.False(reminders.TryTakeIntro(claudeConnected: true, Now.AddMinutes(-10)));
        store.Settings.Providers.ClaudeCode.Polling = true;
        Assert.False(reminders.TryTakeIntro(claudeConnected: true, null));
        Assert.False(store.Settings.Hints.PollingIntroShown);
        Assert.Equal(0, store.Updates);
    }

    // ---------------- safety handling of a poll report (B1) ----------------

    private static PollReport SignedOutReport() =>
        new(PollDecision.RanCommand, null, new UsageCommandResult(UsageCommandOutcome.SignedOutDuringPoll, 0, TimeSpan.Zero, [], null),
            null, AuthState.SignedIn, AuthState.SignedOut);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Signed_out_during_poll_auto_disables_even_after_cancel(bool cancelled)
    {
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = true;
        store.Settings.Providers.ClaudeCode.PollingConsentAt = Now;
        var toast = new FakeToast();
        var errors = new List<string>();

        var process = ClaudePollingSafety.HandleSafety(SignedOutReport(), cancelled, store.Update, toast, En, errors.Add);

        Assert.Equal(!cancelled, process);
        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Null(store.Settings.Providers.ClaudeCode.PollingConsentAt);
        Assert.Single(toast.Shown);
        Assert.Single(errors);
    }

    [Fact]
    public void Other_reports_after_cancel_are_dropped_without_side_effects()
    {
        var store = new Store();
        var toast = new FakeToast();

        Assert.False(ClaudePollingSafety.HandleSafety(Ran(UsageCommandOutcome.Ok), true, store.Update, toast, En, _ => { }));
        Assert.True(ClaudePollingSafety.HandleSafety(Ran(UsageCommandOutcome.Ok), false, store.Update, toast, En, _ => { }));
        Assert.Equal(0, store.Updates);
        Assert.Empty(toast.Shown);
    }

    [Fact]
    public async Task Loop_raises_a_signed_out_report_even_when_cancelled_during_the_poll()
    {
        using var cts = new CancellationTokenSource();
        var reports = new List<PollReport>();
        var loop = new ClaudePollLoop(
            _ => { cts.Cancel(); return Task.FromResult(SignedOutReport()); },
            () => throw new IOException("state file locked"),
            TimeSpan.FromMinutes(15), () => Now, TimeSpan.FromMinutes(5), (_, _) => Task.CompletedTask);
        loop.Polled += (report, _, _) => reports.Add(report);

        await loop.RunAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(UsageCommandOutcome.SignedOutDuringPoll, Assert.Single(reports).Command?.Outcome);
    }

    [Fact]
    public void Polling_runs_only_with_consent()
    {
        Assert.False(ClaudePollingSafety.PollingAllowed(new ClaudeCodeSettings { Polling = true }));
        Assert.False(ClaudePollingSafety.PollingAllowed(new ClaudeCodeSettings { Polling = false, PollingConsentAt = Now }));
        Assert.True(ClaudePollingSafety.PollingAllowed(new ClaudeCodeSettings { Polling = true, PollingConsentAt = Now }));
    }

    [Fact]
    public void Consent_body_names_the_poll_interval()
    {
        Assert.Contains("at most every 30 minutes", PollingConsent.Body1(En, 30));
        Assert.Contains("每 30 分鐘", PollingConsent.Body1(MakeLoc("zh-Hant"), 30));
    }

    // ---------------- in-flight marker at startup (loop-back 2) ----------------

    private sealed class MarkerDir : IDisposable
    {
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "quotabot-tests", Guid.NewGuid().ToString("N"));
        public string Marker => Path.Combine(Dir, ClaudeSpawnMarker.FileName);
        public MarkerDir() { Directory.CreateDirectory(Dir); File.WriteAllText(Marker, "2026-10-07T12:00:00+08:00"); }
        public void Dispose() { try { Directory.Delete(Dir, true); } catch (IOException) { } }
    }

    [Fact]
    public async Task Marker_with_signed_out_cli_auto_disables_and_is_removed()
    {
        using var dir = new MarkerDir();
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = true;
        store.Settings.Providers.ClaudeCode.PollingConsentAt = Now;
        var toast = new FakeToast();
        var errors = new List<string>();

        var allowed = await ClaudePollingSafety.CheckInflightMarkerAsync(dir.Marker, _ => Task.FromResult(AuthState.SignedOut),
            store.Update, toast, En, errors.Add, _ => { });

        Assert.True(allowed);
        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Null(store.Settings.Providers.ClaudeCode.PollingConsentAt);
        Assert.Single(toast.Shown);
        Assert.NotEmpty(errors);
        Assert.False(File.Exists(dir.Marker));
    }

    [Fact]
    public async Task Marker_with_signed_in_cli_is_removed_quietly()
    {
        using var dir = new MarkerDir();
        var store = new Store();
        var toast = new FakeToast();

        var allowed = await ClaudePollingSafety.CheckInflightMarkerAsync(dir.Marker, _ => Task.FromResult(AuthState.SignedIn),
            store.Update, toast, En, _ => { }, _ => { });

        Assert.True(allowed);
        Assert.Equal(0, store.Updates);
        Assert.Empty(toast.Shown);
        Assert.False(File.Exists(dir.Marker));
    }

    [Fact]
    public async Task Marker_with_unknown_auth_is_kept_and_blocks_polling()
    {
        using var dir = new MarkerDir();
        var store = new Store();
        var warnings = new List<string>();

        var allowed = await ClaudePollingSafety.CheckInflightMarkerAsync(dir.Marker, _ => Task.FromResult(AuthState.Unknown),
            store.Update, new FakeToast(), En, _ => { }, warnings.Add);

        Assert.False(allowed);
        Assert.Single(warnings);
        Assert.True(File.Exists(dir.Marker));
    }

    private static InflightMarkerGate Gate(string marker, Func<AuthState> auth, Store store, Action<string> log, Func<int> onCheck) =>
        new(marker, _ => { onCheck(); return Task.FromResult(auth()); }, store.Update, new FakeToast(), En, log, log);

    [Fact]
    public void Marker_and_polling_off_runs_no_check_and_keeps_the_marker()
    {
        using var dir = new MarkerDir();
        var checks = 0;
        // Polling off: the hub never asks the gate, so constructing it must not check anything.
        _ = Gate(dir.Marker, () => AuthState.SignedIn, new Store(), _ => { }, () => ++checks);

        Assert.Equal(0, checks);
        Assert.True(File.Exists(dir.Marker));
    }

    [Fact]
    public async Task Marker_is_resolved_before_the_first_poll_once_polling_is_allowed()
    {
        using var dir = new MarkerDir();
        var checks = 0;
        var resolved = 0;
        var auth = new TaskCompletionSource<AuthState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new InflightMarkerGate(dir.Marker, _ => { ++checks; return auth.Task; }, new Store().Update, new FakeToast(), En,
            _ => { }, _ => { });

        Assert.False(gate.ReadyToPoll(() => resolved++)); // starts the check; no poll yet
        Assert.False(gate.ReadyToPoll(() => resolved++)); // still pending: no second check
        auth.SetResult(AuthState.SignedIn);
        await gate.Pending!.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, checks);
        Assert.Equal(1, resolved);
        Assert.True(gate.ReadyToPoll(() => resolved++));
        Assert.False(File.Exists(dir.Marker));
        Assert.Null(gate.NoticeKey);
    }

    [Fact]
    public async Task Unknown_marker_check_blocks_polling_with_the_paused_notice()
    {
        using var dir = new MarkerDir();
        var gate = Gate(dir.Marker, () => AuthState.Unknown, new Store(), _ => { }, () => 0);

        Assert.False(gate.ReadyToPoll(() => { }));
        await gate.Pending!;

        Assert.False(gate.ReadyToPoll(() => { }));
        Assert.True(gate.Blocked);
        Assert.Equal("ClaudePollingPausedNotice", gate.NoticeKey);
        Assert.True(File.Exists(dir.Marker));
    }

    [Fact]
    public async Task Signed_out_marker_check_sets_the_auto_disabled_notice()
    {
        using var dir = new MarkerDir();
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = true;
        store.Settings.Providers.ClaudeCode.PollingConsentAt = Now;
        var gate = Gate(dir.Marker, () => AuthState.SignedOut, store, _ => { }, () => 0);

        gate.ReadyToPoll(() => { });
        await gate.Pending!;

        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Equal("ClaudePollingAutoDisabled", gate.NoticeKey);
        Assert.False(File.Exists(dir.Marker));
    }

    [Fact]
    public void Without_a_marker_the_gate_is_ready_at_once()
    {
        var gate = Gate(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), () => AuthState.SignedOut, new Store(), _ => { }, () => 0);
        Assert.True(gate.ReadyToPoll(() => { }));
        Assert.Null(gate.Pending);
    }

    [Fact]
    public void Paused_notice_comes_back_after_polling_is_toggled_off_and_on()
    {
        var notice = ClaudeNoticeRules.OnConfigure("ClaudePollingPausedNotice", allowed: false, markerBlocked: true);
        Assert.Null(notice);
        notice = ClaudeNoticeRules.OnConfigure(notice, allowed: true, markerBlocked: true);
        Assert.Equal("ClaudePollingPausedNotice", notice);
    }

    [Fact]
    public void Other_notices_are_left_alone_on_configure()
    {
        Assert.Equal("ClaudePollingAutoDisabled", ClaudeNoticeRules.OnConfigure("ClaudePollingAutoDisabled", allowed: false, markerBlocked: false));
        Assert.Null(ClaudeNoticeRules.OnConfigure(null, allowed: true, markerBlocked: false));
    }

    [Fact]
    public void Paused_notice_replaces_the_waiting_line()
    {
        var vm = ProviderVm.Build(En, [], Now, claude: new ClaudeExtras(Shown: true, Remind: false, NoticeKey: "ClaudePollingPausedNotice")).Single();

        Assert.Equal(En["ClaudePollingPausedNotice"], vm.LoggedOutText);
        Assert.False(vm.HasHint);
    }

    [Fact]
    public void Signed_out_pre_check_with_marker_gets_the_auto_disabled_notice()
    {
        var result = new UsageCommandResult(UsageCommandOutcome.SignedOutDuringPoll, null, TimeSpan.Zero, [], null);
        Assert.Equal("ClaudePollingAutoDisabled", ClaudePollingSafety.NoticeKeyFor(PollDecision.CliSignedOut, UsageCommandOutcome.SignedOutDuringPoll));
        Assert.NotNull(result);
    }

    [Fact]
    public async Task No_marker_means_no_check()
    {
        var checks = 0;
        var allowed = await ClaudePollingSafety.CheckInflightMarkerAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            _ => { checks++; return Task.FromResult(AuthState.SignedOut); }, new Store().Update, new FakeToast(), En, _ => { }, _ => { });
        Assert.True(allowed);
        Assert.Equal(0, checks);
    }

    [Fact]
    public async Task Unreadable_state_during_a_logout_pause_does_not_end_the_loop()
    {
        var outcomes = new Queue<UsageCommandOutcome>([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok]);
        var polls = 0;
        using var cts = new CancellationTokenSource();
        var loop = new ClaudePollLoop(_ => { Interlocked.Increment(ref polls); return Task.FromResult(Ran(outcomes.Dequeue())); },
            () => throw new System.Text.Json.JsonException("half-written"),
            TimeSpan.FromMinutes(15), () => Now, TimeSpan.FromMinutes(5),
            (t, ct) => t == TimeSpan.FromMinutes(15) ? Task.Delay(Timeout.Infinite, ct) : Task.CompletedTask);

        var run = loop.RunAsync(cts.Token);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!loop.LoggedOut && DateTime.UtcNow < deadline)
            await Task.Delay(10);
        loop.StateFileChanged();
        while (Volatile.Read(ref polls) < 2 && DateTime.UtcNow < deadline)
            await Task.Delay(10);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, polls);
        Assert.True(run.IsCompletedSuccessfully);
    }

    // ---------------- account switch (non-blocker 6) ----------------

    private static ClaudeUsageCacheState State(string? account, DateTimeOffset? observed) =>
        new(account, observed is { } at ? new Snapshot(Provider.ClaudeCode, at, SnapshotSource.ClaudeUsageCache, []) : null);

    [Fact]
    public void Account_switch_forgets_the_old_data_and_applies_the_new_cache()
    {
        var (forget, apply) = ClaudeCacheDecision.Decide("old", State("new", Now.AddHours(-3)), shownObservedAt: Now.AddMinutes(-1));
        Assert.True(forget);
        Assert.True(apply);
    }

    [Fact]
    public void Same_account_applies_only_a_newer_snapshot()
    {
        Assert.Equal((false, false), ClaudeCacheDecision.Decide("u1", State("u1", Now.AddHours(-3)), Now.AddMinutes(-1)));
        Assert.Equal((false, true), ClaudeCacheDecision.Decide("u1", State("u1", Now), Now.AddMinutes(-1)));
        Assert.Equal((false, true), ClaudeCacheDecision.Decide(null, State("u1", Now), null));
        Assert.Equal((false, false), ClaudeCacheDecision.Decide(null, State("u1", null), null));
    }

    [Fact]
    public void Logout_forgets_the_old_data()
    {
        Assert.Equal((true, false), ClaudeCacheDecision.Decide("u1", State(null, null), Now));
    }

    // ---------------- consent ----------------

    [Fact]
    public void Consent_cancel_leaves_polling_off()
    {
        var store = new Store();
        PollingConsent.Apply(accepted: false, store.Update, Now);
        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Null(store.Settings.Providers.ClaudeCode.PollingConsentAt);
    }

    [Fact]
    public void Consent_turn_on_sets_polling_and_the_consent_time()
    {
        var store = new Store();
        PollingConsent.Apply(accepted: true, store.Update, Now);
        Assert.True(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Equal(Now, store.Settings.Providers.ClaudeCode.PollingConsentAt);
    }

    [Fact]
    public void Turning_polling_off_is_immediate()
    {
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = true;
        PollingConsent.TurnOff(store.Update);
        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
    }

    // ---------------- auto-disable ----------------

    private sealed class FakeToast : IToastSink
    {
        public List<string> Shown = [];
        public bool Show(string body)
        {
            Shown.Add(body);
            return true;
        }
    }

    [Fact]
    public void Auto_disable_turns_polling_off_clears_consent_and_toasts_even_with_toasts_off()
    {
        var store = new Store();
        store.Settings.Providers.ClaudeCode.Polling = true;
        store.Settings.Providers.ClaudeCode.PollingConsentAt = Now.AddDays(-1);
        store.Settings.Alerts.Toast = false;
        var toast = new FakeToast();

        ClaudePollingSafety.AutoDisable(store.Update, toast, En);

        Assert.False(store.Settings.Providers.ClaudeCode.Polling);
        Assert.Null(store.Settings.Providers.ClaudeCode.PollingConsentAt);
        Assert.Equal([En["ClaudePollingAutoDisabled"]], toast.Shown);
    }

    [Theory]
    [InlineData(UsageCommandOutcome.SignedOutDuringPoll, "ClaudePollingAutoDisabled")]
    [InlineData(UsageCommandOutcome.CliNotFound, "ClaudeCliNotFoundNotice")]
    public void Notice_for_command_outcomes(UsageCommandOutcome outcome, string key) =>
        Assert.Equal(key, ClaudePollingSafety.NoticeKeyFor(PollDecision.RanCommand, outcome));

    [Fact]
    public void Notice_for_decisions()
    {
        Assert.Equal("ClaudeCliSignedOutNotice", ClaudePollingSafety.NoticeKeyFor(PollDecision.CliSignedOut, null));
        Assert.Null(ClaudePollingSafety.NoticeKeyFor(PollDecision.RanCommand, UsageCommandOutcome.Ok));
        Assert.Null(ClaudePollingSafety.NoticeKeyFor(PollDecision.UsedCache, null));
        Assert.Null(ClaudePollingSafety.NoticeKeyFor(PollDecision.AuthUnknown, null));
    }

    // ---------------- loop ----------------

    private static PollReport Ran(UsageCommandOutcome outcome) =>
        new(PollDecision.RanCommand, null, new UsageCommandResult(outcome, 0, TimeSpan.Zero, [], null), null);

    /// <param name="wait">Each interval wait; false ends the loop (as a cancel would).</param>
    private static ClaudePollLoop Loop(Func<CancellationToken, Task<PollReport>> poll, Func<CancellationToken, Task<bool>> wait) =>
        new(poll, () => new ClaudeUsageCacheState("u1", null), TimeSpan.FromMinutes(15), () => Now, TimeSpan.FromMinutes(5),
            async (_, ct) =>
            {
                if (!await wait(ct))
                    throw new OperationCanceledException();
            });

    [Theory]
    [InlineData(UsageCommandOutcome.CliNotFound)]
    [InlineData(UsageCommandOutcome.SignedOutDuringPoll)]
    public async Task Cli_not_found_and_signed_out_during_poll_stop_the_loop(UsageCommandOutcome outcome)
    {
        var count = 0;
        var loop = Loop(_ => Task.FromResult(Ran(outcome)), _ => Task.FromResult(true));
        loop.Polled += (_, _, _) => count++;

        await loop.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Cli_signed_out_retries_at_the_next_interval()
    {
        var count = 0;
        var waits = 0;
        var loop = Loop(_ => Task.FromResult(new PollReport(PollDecision.CliSignedOut, null, null, null, AuthState.SignedOut)),
            _ => Task.FromResult(++waits < 3));
        loop.Polled += (_, _, _) => count++;

        await loop.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, count);
        Assert.False(loop.LoggedOut);
    }

    // ---------------- views ----------------

    private static IReadOnlyList<ProviderView> ClaudeViews(TimeSpan age)
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now - age, SnapshotSource.ClaudeUsageCache,
            [new Window("five_hour", 22, Now.AddHours(2), 300)]), Now - age);
        return tracker.Views(Now, [Provider.ClaudeCode]);
    }

    [Fact]
    public void Stale_claude_gets_the_hint_line_link_and_strip_marker()
    {
        var vm = ProviderVm.Build(En, ClaudeViews(TimeSpan.FromHours(5)), Now,
            claude: new ClaudeExtras(Shown: true, Remind: true, NoticeKey: null)).Single();

        Assert.Equal(En["ClaudeStaleHint"], vm.Hint);
        Assert.True(vm.HasHint);
        Assert.Equal(En["PollingLink"], vm.HintLink);
        Assert.True(vm.HasStrip);
        Assert.False(vm.LoggedOut);
    }

    [Fact]
    public void Fresh_claude_or_polling_on_gets_no_hint()
    {
        var vm = ProviderVm.Build(En, ClaudeViews(TimeSpan.FromMinutes(5)), Now,
            claude: new ClaudeExtras(Shown: true, Remind: false, NoticeKey: null)).Single();

        Assert.False(vm.HasHint);
        Assert.Equal("", vm.Hint);
    }

    [Fact]
    public void Connected_claude_without_snapshot_gets_the_no_data_block()
    {
        var vm = ProviderVm.Build(En, [], Now, claude: new ClaudeExtras(Shown: true, Remind: true, NoticeKey: null)).Single();

        Assert.Equal("Claude", vm.Name);
        Assert.Equal(En["ClaudeNoDataNotice"], vm.Hint);
        Assert.True(vm.HasHint);
        Assert.False(vm.HasStrip);
        Assert.Empty(vm.Windows);
        Assert.Equal("/usage", vm.StripLine2);
    }

    [Fact]
    public void No_snapshot_while_polling_is_on_says_waiting_without_a_link()
    {
        var vm = ProviderVm.Build(En, [], Now, claude: new ClaudeExtras(Shown: true, Remind: false, NoticeKey: null)).Single();

        Assert.Equal(En["ClaudeWaitingNotice"], vm.Hint);
        Assert.Equal("Waiting for Claude usage…", vm.Hint);
        Assert.False(vm.HasHintLink);
    }

    [Fact]
    public void Hidden_claude_gets_no_block()
    {
        Assert.Empty(ProviderVm.Build(En, [], Now, claude: new ClaudeExtras(Shown: false, Remind: true, NoticeKey: null)));
    }

    [Fact]
    public void Polling_notice_is_shown_as_the_notice_line()
    {
        var vm = ProviderVm.Build(En, ClaudeViews(TimeSpan.FromMinutes(20)), Now,
            claude: new ClaudeExtras(Shown: true, Remind: false, NoticeKey: "ClaudeCliSignedOutNotice")).Single();

        Assert.True(vm.LoggedOut);
        Assert.Equal(En["ClaudeCliSignedOutNotice"], vm.LoggedOutText);
    }

    // ---------------- Robot reminder Bubble ----------------

    [Fact]
    public void Robot_polling_hint_bubble_names_the_age()
    {
        var engine = new BubbleEngine(En, () => Now, new Random(1));
        var bubble = engine.PollingHint(Now.AddHours(-5));
        Assert.Equal(En.Format("BubblePollingHint", Format.Duration(En, TimeSpan.FromHours(5), compact: false)), bubble.Text);
        Assert.Contains("5h", bubble.Text);

        Assert.Equal(En["ClaudeNoDataNotice"], engine.PollingHint(null).Text);
    }
}
