using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.Core.Tests;

public sealed class UsageTrackerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset R5 = Now.AddHours(2);
    private static readonly DateTimeOffset R7 = Now.AddDays(3);

    private static Snapshot Snap(Provider p, DateTimeOffset at, params Window[] windows) =>
        new(p, at, p == Provider.Codex ? SnapshotSource.CodexRollout : SnapshotSource.ClaudeUsageCache, windows);

    private static Window W5(double used, DateTimeOffset? reset = null) => new("five_hour", used, reset ?? R5, 300);
    private static Window W7(double used, DateTimeOffset? reset = null) => new("seven_day", used, reset ?? R7, 10080);

    [Fact]
    public void First_apply_connects_and_baselines_silently()
    {
        var t = new UsageTracker(90);

        var events = t.Apply(Snap(Provider.ClaudeCode, Now, W5(95), W7(42)), Now);

        Assert.Equal([new Connected(Provider.ClaudeCode)], events);
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(96), W7(49)), Now));
    }

    [Fact]
    public void Steps_per_ten_percent_per_window_emit_highest_only_and_dedupe()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(5), W7(12), new Window("seven_day_sonnet", 0, R7, 10080)), Now);

        var events = t.Apply(Snap(Provider.ClaudeCode, Now, W5(34), W7(21), new Window("seven_day_sonnet", 10, R7, 10080)), Now);

        Assert.Equal(
            [
                new UsageStep(Provider.ClaudeCode, "five_hour", 30),
                new UsageStep(Provider.ClaudeCode, "seven_day", 20),
                new UsageStep(Provider.ClaudeCode, "seven_day_sonnet", 10),
            ],
            events);
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(39), W7(29), new Window("seven_day_sonnet", 10, R7, 10080)), Now));
    }

    [Fact]
    public void Alert_crosses_once_per_instance_with_current_threshold()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(75)), Now);
        t.AlertThresholdPercent = 80;

        var events = t.Apply(Snap(Provider.ClaudeCode, Now, W5(81)), Now);

        Assert.Equal([new UsageStep(Provider.ClaudeCode, "five_hour", 80), new AlertCrossed(Provider.ClaudeCode, "five_hour", 80)], events);
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(85)), Now));
    }

    [Fact]
    public void Tick_reports_reset_once_and_rearms()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(95)), Now);

        Assert.Empty(t.Tick(R5.AddSeconds(-1)));
        Assert.Equal([new ResetOccurred(Provider.ClaudeCode, "five_hour")], t.Tick(R5));
        Assert.Empty(t.Tick(R5.AddMinutes(1)));

        // The new instance arrives: no second Reset, and steps/alerts fire again.
        var next = R5.AddHours(5);
        var events = t.Apply(Snap(Provider.ClaudeCode, R5.AddMinutes(1), W5(92, next)), R5.AddMinutes(1));
        Assert.Equal([new UsageStep(Provider.ClaudeCode, "five_hour", 90), new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], events);
    }

    [Fact]
    public void New_instance_without_tick_emits_reset_and_rearms()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(95)), Now);

        var events = t.Apply(Snap(Provider.ClaudeCode, Now, W5(12, R5.AddHours(5))), Now);

        Assert.Equal([new ResetOccurred(Provider.ClaudeCode, "five_hour"), new UsageStep(Provider.ClaudeCode, "five_hour", 10)], events);
    }

    [Fact]
    public void Reset_jitter_within_sixty_seconds_is_the_same_instance()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(50)), Now);
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(51, R5.AddSeconds(60))), Now));
    }

    [Fact]
    public void Logged_out_emits_once_until_next_apply_and_sets_view_flag()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(5)), Now);

        Assert.Equal([new LoggedOut(Provider.ClaudeCode)], t.ReportLoggedOut(Provider.ClaudeCode));
        Assert.Empty(t.ReportLoggedOut(Provider.ClaudeCode));
        Assert.True(t.Views(Now, [Provider.ClaudeCode]).Single().LoggedOut);

        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(5)), Now));
        Assert.False(t.Views(Now, [Provider.ClaudeCode]).Single().LoggedOut);
        Assert.Equal([new LoggedOut(Provider.ClaudeCode)], t.ReportLoggedOut(Provider.ClaudeCode));
    }

    [Fact]
    public void Forget_makes_the_next_apply_connect_again()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.Codex, Now, W5(5)), Now);
        t.Forget(Provider.Codex);

        Assert.Empty(t.Views(Now, [Provider.Codex]));
        Assert.Equal([new Connected(Provider.Codex)], t.Apply(Snap(Provider.Codex, Now, W5(55)), Now));
    }

    [Fact]
    public void Codex_dip_keeps_max_within_same_window_only()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.Codex, Now, W5(14)), Now);
        t.Apply(Snap(Provider.Codex, Now.AddMinutes(1), W5(13, R5.AddSeconds(30))), Now);
        Assert.Equal(14, t.Views(Now, [Provider.Codex]).Single().Windows[0].UsedPercent);

        t.Apply(Snap(Provider.Codex, Now.AddMinutes(2), W5(2, R5.AddHours(5))), Now);
        Assert.Equal(2, t.Views(Now, [Provider.Codex]).Single().Windows[0].UsedPercent);

        t.Apply(Snap(Provider.ClaudeCode, Now, W5(14)), Now);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(13)), Now);
        Assert.Equal(13, t.Views(Now, [Provider.ClaudeCode]).Single().Windows[0].UsedPercent);
    }

    [Fact]
    public void Views_map_kind_model_reset_expiry_stale_marker_and_order()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.Codex, Now.AddMinutes(-61), W5(70, Now.AddSeconds(-1)), new Window("window_1440", 5, null, 1440)), Now);
        t.Apply(Snap(Provider.ClaudeCode, Now.AddMinutes(-120), W5(7), W7(21), new Window("seven_day_sonnet", 3, R7, 10080)), Now);

        var views = t.Views(Now, [Provider.Codex, Provider.ClaudeCode]);

        Assert.Equal([Provider.Codex, Provider.ClaudeCode], views.Select(v => v.Provider));
        var codex = views[0];
        Assert.True(codex.ShowStaleMarker);
        Assert.Equal(new WindowView("five_hour", WindowKind.FiveHour, 300, null, 0, Now.AddSeconds(-1), true), codex.Windows[0]);
        Assert.Equal(new WindowView("window_1440", WindowKind.Other, 1440, null, 5, null, false), codex.Windows[1]);
        var claude = views[1];
        Assert.False(claude.ShowStaleMarker);
        Assert.Equal(new WindowView("seven_day", WindowKind.Week, 10080, null, 21, R7, false), claude.Windows[1]);
        Assert.Equal(new WindowView("seven_day_sonnet", WindowKind.Week, 10080, "Sonnet", 3, R7, false), claude.Windows[2]);
        Assert.Equal("five_hour", claude.StripWindow!.Id);

        Assert.False(t.Views(Now.AddMinutes(-60), [Provider.Codex]).Single().ShowStaleMarker);
    }

    [Fact]
    public void Strip_window_falls_back_to_shortest_general_window()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.Codex, Now,
            new Window("seven_day_x", 1, R7, 60),
            new Window("window_unknown", 1, R7, null),
            W7(1),
            new Window("window_1440", 1, R7, 1440)), Now);
        Assert.Equal("window_1440", t.Views(Now, [Provider.Codex]).Single().StripWindow!.Id);

        t.Apply(Snap(Provider.ClaudeCode, Now, new Window("seven_day_opus", 1, R7, 10080)), Now);
        Assert.Null(t.Views(Now, [Provider.ClaudeCode]).Single().StripWindow);

        t.Apply(Snap(Provider.ClaudeCode, Now, new Window("a", 1, R7, null), new Window("b", 1, R7, null)), Now);
        Assert.Equal("a", t.Views(Now, [Provider.ClaudeCode]).Single().StripWindow!.Id);
    }

    [Fact]
    public void Mood_uses_general_five_hour_windows_of_connected_providers()
    {
        var t = new UsageTracker(90);
        Assert.Equal(Mood.Sleep, t.Mood(Now, [Provider.ClaudeCode, Provider.Codex]));

        t.Apply(Snap(Provider.ClaudeCode, Now, W7(99)), Now);
        Assert.Equal(Mood.Chill, t.Mood(Now, [Provider.ClaudeCode]));
        Assert.Equal(Mood.Sleep, t.Mood(Now, [Provider.Codex]));

        t.Apply(Snap(Provider.Codex, Now, W5(49.9)), Now);
        Assert.Equal(Mood.Chill, t.Mood(Now, [Provider.ClaudeCode, Provider.Codex]));
        t.Apply(Snap(Provider.Codex, Now, W5(50)), Now);
        Assert.Equal(Mood.Sweat, t.Mood(Now, [Provider.ClaudeCode, Provider.Codex]));
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(80), W7(1)), Now);
        Assert.Equal(Mood.Panic, t.Mood(Now, [Provider.ClaudeCode, Provider.Codex]));
        Assert.Equal(Mood.Sweat, t.Mood(Now, [Provider.Codex]));

        // An expired five-hour window counts as 0%.
        Assert.Equal(Mood.Chill, t.Mood(R5, [Provider.ClaudeCode, Provider.Codex]));
    }

    [Fact]
    public void Window_first_seen_without_reset_adopts_it_then_resets_and_rearms()
    {
        var t = new UsageTracker(90);
        t.Apply(Snap(Provider.ClaudeCode, Now, new Window("five_hour", 0, null, 300)), Now);

        Assert.Equal(
            [new UsageStep(Provider.ClaudeCode, "five_hour", 90), new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)],
            t.Apply(Snap(Provider.ClaudeCode, Now, W5(95)), Now));
        Assert.Equal([new ResetOccurred(Provider.ClaudeCode, "five_hour")], t.Tick(R5));

        var events = t.Apply(Snap(Provider.ClaudeCode, R5, W5(95, R5.AddHours(5))), R5);
        Assert.Equal([new UsageStep(Provider.ClaudeCode, "five_hour", 90), new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], events);
    }

    [Fact]
    public void Raising_the_threshold_alerts_again_and_lowering_does_not()
    {
        var t = new UsageTracker(70);
        t.Apply(Snap(Provider.ClaudeCode, Now, W5(0)), Now);
        Assert.Contains(new AlertCrossed(Provider.ClaudeCode, "five_hour", 70), t.Apply(Snap(Provider.ClaudeCode, Now, W5(75)), Now));

        t.AlertThresholdPercent = 90;
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(79)), Now));
        Assert.Equal(
            [new UsageStep(Provider.ClaudeCode, "five_hour", 90), new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)],
            t.Apply(Snap(Provider.ClaudeCode, Now, W5(91)), Now));

        t.AlertThresholdPercent = 80;
        Assert.Empty(t.Apply(Snap(Provider.ClaudeCode, Now, W5(92)), Now));
    }
}
