using QuotaBot.App.Localization;
using QuotaBot.App.Presentation;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;
using Window = QuotaBot.Core.Usage.Window;

namespace QuotaBot.App.Tests;

public sealed class BubbleEngineTests
{
    // Monday 12:00 +08:00.
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));

    private static Loc Lang(string language)
    {
        var loc = new Loc();
        loc.SetLanguage(language);
        return loc;
    }

    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; } = BubbleEngineTests.Now;
    }

    private static BubbleEngine Engine(string lang = "en", Clock? clock = null, int seed = 1)
    {
        clock ??= new Clock();
        return new BubbleEngine(Lang(lang), () => clock.Now, new Random(seed));
    }

    /// <param name="claude">(5h, week) Usage; null = no Snapshot.</param>
    private static IReadOnlyList<ProviderView> Views((double FiveHour, double Week)? claude, (double FiveHour, double Week)? codex,
        TimeSpan? codexAge = null, TimeSpan? claudeFiveHourResetIn = null)
    {
        var tracker = new UsageTracker(90);
        if (claude is { } c)
        {
            tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache,
            [
                new Window("five_hour", c.FiveHour, Now + (claudeFiveHourResetIn ?? new TimeSpan(2, 10, 0)), 300),
                new Window("seven_day", c.Week, new DateTimeOffset(2026, 10, 6, 19, 0, 0, TimeSpan.FromHours(8)), 10080),
            ]), Now);
        }
        if (codex is { } x)
        {
            tracker.Apply(new Snapshot(Provider.Codex, Now - (codexAge ?? TimeSpan.FromMinutes(5)), SnapshotSource.CodexRollout,
            [
                new Window("five_hour", x.FiveHour, Now + new TimeSpan(3, 0, 0), 300),
                new Window("seven_day", x.Week, new DateTimeOffset(2026, 10, 8, 7, 30, 0, TimeSpan.FromHours(8)), 10080),
            ]), Now);
        }
        return tracker.Views(Now, [Provider.ClaudeCode, Provider.Codex]);
    }

    // ---------------- placeholders ----------------

    [Theory]
    [InlineData("en", 19, 0, "Tue 7pm")]
    [InlineData("en", 19, 30, "Tue 7:30pm")]
    [InlineData("en", 0, 0, "Tue 12am")]
    [InlineData("en", 12, 5, "Tue 12:05pm")]
    [InlineData("zh-Hant", 19, 0, "週二 19:00")]
    [InlineData("zh-Hant", 7, 30, "週二 07:30")]
    public void Reset_at_formats(string lang, int hour, int minute, string expected) =>
        Assert.Equal(expected, Format.ResetAt(Lang(lang), new DateTimeOffset(2026, 10, 6, hour, minute, 0, TimeSpan.FromHours(8))));

    // ---------------- hover ----------------

    [Fact]
    public void Hover_summarises_each_provider_in_english()
    {
        var bubble = Engine().Hover(Views((42, 30), (13, 4)));
        Assert.Equal(["Claude 5h 42% · resets in 2h 10m", "Codex 5h 13% · resets in 3h 00m"], bubble.Lines);
        Assert.Equal(TimeSpan.FromSeconds(6), bubble.Duration);
    }

    [Fact]
    public void Hover_summarises_in_chinese_with_stale_codex_line()
    {
        var bubble = Engine("zh-Hant").Hover(Views((42, 30), (13, 4), codexAge: TimeSpan.FromMinutes(75)));
        Assert.Equal(
            ["Claude 5小時 42% · 2小時10分後重置", "Codex 5小時 13% · 3小時00分後重置", "Codex 1小時15分前更新，其他裝置的用量可能未計入"],
            bubble.Lines);
    }

    [Fact]
    public void Hover_shows_fresh_window_and_stale_line_in_english()
    {
        var bubble = Engine().Hover(Views((70, 30), (13, 4), codexAge: TimeSpan.FromMinutes(75), claudeFiveHourResetIn: TimeSpan.FromMinutes(-5)));
        Assert.Equal("Claude 5h fresh — 0%", bubble.Lines[0]);
        Assert.Equal("Codex seen 1h 15m ago — other devices may be missing", bubble.Lines[2]);
    }

    [Fact]
    public void Hover_with_no_data_says_zzz()
    {
        var bubble = Engine().Hover([]);
        Assert.Equal(["Zzz… wake me when you use Claude or Codex."], bubble.Lines);
        Assert.Equal(TimeSpan.FromSeconds(4), bubble.Duration);
    }

    // ---------------- events ----------------

    [Fact]
    public void Highest_priority_event_wins()
    {
        var views = Views((92, 30), (13, 4));
        var engine = Engine();
        UsageEvent[] all =
        [
            new Connected(Provider.Codex),
            new UsageStep(Provider.ClaudeCode, "five_hour", 90),
            new ResetOccurred(Provider.Codex, "five_hour"),
            new AlertCrossed(Provider.ClaudeCode, "five_hour", 90),
        ];
        Assert.Equal("Heads up! Claude 5h passed 90%.", engine.ForEvents(all, views, Both)!.Text);
        Assert.Equal("Codex 5h reset — fresh quota! 🎉", engine.ForEvents(all[..3], views, Both)!.Text);
        Assert.Equal("Claude 5h just hit 90%.", engine.ForEvents(all[..2], views, Both)!.Text);
        Assert.Equal("Hi! I can see your Codex usage now.", engine.ForEvents(all[..1], views, Both)!.Text);
        Assert.Equal("Claude Code looks logged out — run /login.", engine.ForEvents([new LoggedOut(Provider.ClaudeCode)], views, Both)!.Text);
        Assert.Null(engine.ForEvents([], views, Both));
    }

    [Fact]
    public void Event_lines_in_chinese()
    {
        var views = Views((92, 30), (13, 4));
        var engine = Engine("zh-Hant");
        Assert.Equal("注意！Claude 5小時 已超過 90%。", engine.ForEvents([new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], views, Both)!.Text);
        Assert.Equal("Codex 本週 剛到 20%。", engine.ForEvents([new UsageStep(Provider.Codex, "seven_day", 20)], views, Both)!.Text);
        Assert.Equal("Codex 5小時 已重置，額度回滿！🎉", engine.ForEvents([new ResetOccurred(Provider.Codex, "five_hour")], views, Both)!.Text);
    }

    // ---------------- idle ----------------

    [Fact]
    public void Idle_never_repeats_the_last_line()
    {
        var engine = Engine(seed: 42);
        var views = Views((30, 10), (20, 10));
        string? last = null;
        var seen = new HashSet<string>();
        for (var i = 1; i <= 200; i++)
        {
            var text = engine.Idle(Mood.Chill, views)!.Text;
            if (i % 3 == 0)
            {
                Assert.StartsWith("This week:", text);
                continue;
            }
            Assert.NotEqual(last, text);
            last = text;
            seen.Add(text);
        }
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public void Every_third_idle_bubble_is_the_weekly_reminder_for_the_highest_weekly()
    {
        var engine = Engine();
        var views = Views((30, 40), (20, 55));
        engine.Idle(Mood.Chill, views);
        engine.Idle(Mood.Chill, views);
        Assert.Equal("This week: Codex 55% used, resets Thu 7:30am.", engine.Idle(Mood.Chill, views)!.Text);

        var pace = Views((30, 75), (20, 55));
        engine.Idle(Mood.Chill, pace);
        engine.Idle(Mood.Chill, pace);
        Assert.Equal("Weekly Claude is at 75% — pace yourself.", engine.Idle(Mood.Chill, pace)!.Text);
    }

    [Fact]
    public void Weekly_reminder_in_chinese()
    {
        var engine = Engine("zh-Hant");
        var views = Views((30, 40), (20, 10));
        engine.Idle(Mood.Chill, views);
        engine.Idle(Mood.Chill, views);
        Assert.Equal("本週：Claude 已用 40%，週二 19:00 重置。", engine.Idle(Mood.Chill, views)!.Text);
    }

    [Fact]
    public void Other_lines_only_when_the_other_provider_has_room()
    {
        static HashSet<string> Lines(BubbleEngine engine, Mood mood, IReadOnlyList<ProviderView> views)
        {
            var set = new HashSet<string>();
            for (var i = 0; i < 300; i++)
            {
                var text = engine.Idle(mood, views)!.Text;
                if (!text.StartsWith("This week", StringComparison.Ordinal) && !text.StartsWith("Weekly", StringComparison.Ordinal))
                    set.Add(text);
            }
            return set;
        }

        Assert.Contains("Codex has room if you need it.", Lines(Engine(), Mood.Sweat, Views((60, 10), (40, 10))));
        Assert.DoesNotContain("Codex has room if you need it.", Lines(Engine(), Mood.Sweat, Views((60, 10), (55, 10))));
        Assert.DoesNotContain(Lines(Engine(), Mood.Sweat, Views((60, 10), null)), l => l.Contains("has room"));

        Assert.Contains("Switch to Codex for a bit?", Lines(Engine(), Mood.Panic, Views((85, 10), (70, 10))));
        Assert.DoesNotContain("Switch to Codex for a bit?", Lines(Engine(), Mood.Panic, Views((85, 10), (85, 10))));

        var panic = Lines(Engine(), Mood.Panic, Views((85, 10), (70, 10)));
        Assert.Contains("Running hot! 85% — resets in 2h 10m.", panic);
        Assert.Contains("Save the big tasks for after Mon 2:10pm?", panic);
        Assert.Contains("Getting warm: Claude 5h 60%.", Lines(Engine(), Mood.Sweat, Views((60, 10), (40, 10))));
    }

    [Fact]
    public void Sleep_idle_is_the_no_data_line() =>
        Assert.Equal("Zzz… wake me when you use Claude or Codex.", Engine().Idle(Mood.Sleep, [])!.Text);

    [Fact]
    public void Idle_follows_the_interval_and_off()
    {
        var clock = new Clock();
        var engine = Engine(clock: clock);
        var views = Views((30, 10), null);

        Assert.Null(engine.IdleIfDue(Mood.Chill, views)); // off by default
        engine.Interval = TimeSpan.FromMinutes(15);
        Assert.Null(engine.IdleIfDue(Mood.Chill, views));
        clock.Now += TimeSpan.FromMinutes(14);
        Assert.Null(engine.IdleIfDue(Mood.Chill, views));
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.NotNull(engine.IdleIfDue(Mood.Chill, views));
        Assert.Null(engine.IdleIfDue(Mood.Chill, views));
        clock.Now += TimeSpan.FromMinutes(15);
        Assert.NotNull(engine.IdleIfDue(Mood.Chill, views));

        engine.Interval = null;
        clock.Now += TimeSpan.FromHours(5);
        Assert.Null(engine.IdleIfDue(Mood.Chill, views));
    }

    [Fact]
    public void Interval_from_settings_minutes()
    {
        Assert.Null(BubbleEngine.IntervalFrom(0, null));
        Assert.Equal(TimeSpan.FromMinutes(30), BubbleEngine.IntervalFrom(30, null));
        Assert.Equal(TimeSpan.FromSeconds(5), BubbleEngine.IntervalFrom(0, 5));
    }

    [Fact]
    public void Bubble_duration_depends_on_lines_and_length()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), new Bubble(["a"]).Duration);
        Assert.Equal(TimeSpan.FromSeconds(6), new Bubble(["a", "b"]).Duration);
        Assert.Equal(TimeSpan.FromSeconds(4), new Bubble([new string('x', 42)]).Duration);
        Assert.Equal(TimeSpan.FromSeconds(6), new Bubble([new string('x', 43)]).Duration);
        Assert.Equal(TimeSpan.FromSeconds(4), new Bubble([new string('字', 22)], 22).Duration);
        Assert.Equal(TimeSpan.FromSeconds(6), new Bubble([new string('字', 23)], 22).Duration);
        // The engine applies the per-language limit.
        var zh = Engine("zh-Hant").ForEvents([new LoggedOut(Provider.ClaudeCode)], [], Both)!;
        Assert.Equal(TimeSpan.FromSeconds(6), zh.Duration); // "Claude Code 好像登出了，請執行 /login。" is 29 chars
        var en = Engine().ForEvents([new LoggedOut(Provider.ClaudeCode)], [], Both)!;
        Assert.Equal(TimeSpan.FromSeconds(4), en.Duration); // exactly 42 chars
        Assert.Equal(TimeSpan.FromSeconds(4), Engine().ForEvents([new Connected(Provider.Codex)], [], Both)!.Duration);
    }

    private static readonly Provider[] Both = [Provider.ClaudeCode, Provider.Codex];

    private static IReadOnlyList<ProviderView> Only(IReadOnlyList<ProviderView> views, params Provider[] shown) =>
        views.Where(v => shown.Contains(v.Provider)).ToList();

    // ---------------- B1: idle never replaces a visible Bubble ----------------

    [Fact]
    public void Idle_waits_for_a_visible_bubble_to_end()
    {
        var clock = new Clock();
        var engine = Engine(clock: clock);
        var views = Views((30, 10), null);
        engine.Interval = TimeSpan.FromSeconds(3);
        clock.Now += TimeSpan.FromSeconds(3);
        var visibleUntil = clock.Now + TimeSpan.FromSeconds(4);

        Assert.Null(engine.IdleIfDue(Mood.Chill, views, visibleUntil));
        clock.Now += TimeSpan.FromSeconds(2);
        Assert.Null(engine.IdleIfDue(Mood.Chill, views, visibleUntil));
        clock.Now += TimeSpan.FromSeconds(2);
        Assert.NotNull(engine.IdleIfDue(Mood.Chill, views, visibleUntil)); // the event Bubble has ended
        Assert.Null(engine.IdleIfDue(Mood.Chill, views, null));
    }

    // ---------------- B3: one Provider set (shown) ----------------

    [Fact]
    public void Hidden_provider_does_not_drive_mood_or_chatter()
    {
        var all = Views((85, 10), (10, 5));
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache, [new Window("five_hour", 85, Now.AddHours(1), 300)]), Now);
        tracker.Apply(new Snapshot(Provider.Codex, Now, SnapshotSource.CodexRollout, [new Window("five_hour", 10, Now.AddHours(1), 300)]), Now);
        Assert.Equal(Mood.Chill, tracker.Mood(Now, [Provider.Codex]));
        Assert.Equal(Mood.Sleep, tracker.Mood(Now, []));

        var shown = Only(all, Provider.Codex);
        var engine = Engine();
        string[] chill = ["All good — Codex 5h at 10%.", "Plenty of room. Go build something!", "Cruising along. I'll keep watch.", "Good pace. Stretch break?"];
        Assert.Contains(engine.Idle(Mood.Chill, shown)!.Text, chill);
        Assert.Equal("Zzz… wake me when you use Claude or Codex.", engine.Idle(Mood.Sleep, Only(all))!.Text);
    }

    [Fact]
    public void Events_from_hidden_providers_make_no_bubble()
    {
        var all = Views((92, 10), (10, 5));
        var engine = Engine();
        UsageEvent alert = new AlertCrossed(Provider.ClaudeCode, "five_hour", 90);
        Assert.Null(engine.ForEvents([alert], Only(all, Provider.Codex), [Provider.Codex]));
        Assert.Equal("Hi! I can see your Codex usage now.",
            engine.ForEvents([alert, new Connected(Provider.Codex)], Only(all, Provider.Codex), [Provider.Codex])!.Text);
        Assert.Null(RobotAnimator.OneShotFor([alert], [Provider.Codex]));
        Assert.Equal("alert", RobotAnimator.OneShotFor([alert], Both));
    }

    [Fact]
    public void Idle_with_no_usable_driver_is_skipped()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.Codex, Now, SnapshotSource.CodexRollout, []), Now);
        var views = tracker.Views(Now, [Provider.Codex]);
        Assert.Null(Engine().Idle(Mood.Panic, views));
    }

    [Fact]
    public void Unknown_window_ids_are_still_formatted_labels()
    {
        var engine = Engine();
        Assert.Equal("Claude Week · Opus just hit 20%.", engine.ForEvents([new UsageStep(Provider.ClaudeCode, "seven_day_opus", 20)], [], Both)!.Text);
        Assert.Equal("Claude 5h just hit 20%.", engine.ForEvents([new UsageStep(Provider.ClaudeCode, "five_hour", 20)], [], Both)!.Text);
        Assert.DoesNotContain("weird_id", engine.ForEvents([new UsageStep(Provider.Codex, "weird_id", 20)], [], Both)!.Text);
    }

    // ---------------- non-blockers ----------------

    [Fact]
    public void Hover_without_reset_time_shows_plain_usage()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache, [new Window("five_hour", 30, null, 300)]), Now);
        var views = tracker.Views(Now, [Provider.ClaudeCode]);
        Assert.Equal(["Claude 5h 30%"], Engine().Hover(views).Lines);
        Assert.Equal(["Claude 5小時 30%"], Engine("zh-Hant").Hover(views).Lines);
    }

    [Fact]
    public void Weekly_reminder_skips_reset_windows()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache,
        [
            new Window("five_hour", 30, Now.AddHours(2), 300),
            new Window("seven_day", 60, Now.AddMinutes(-1), 10080),
        ]), Now);
        var views = tracker.Views(Now, [Provider.ClaudeCode]);
        var engine = Engine();
        engine.Idle(Mood.Chill, views);
        engine.Idle(Mood.Chill, views);
        var third = engine.Idle(Mood.Chill, views)!.Text;
        Assert.DoesNotContain("week", third, StringComparison.OrdinalIgnoreCase);
    }
}
