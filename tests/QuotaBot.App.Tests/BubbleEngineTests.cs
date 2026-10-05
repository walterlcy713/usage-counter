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
        Assert.Equal("Heads up! Claude 5h passed 90%.", engine.ForEvents(all, views)!.Text);
        Assert.Equal("Codex 5h reset — fresh quota! 🎉", engine.ForEvents(all[..3], views)!.Text);
        Assert.Equal("Claude 5h just hit 90%.", engine.ForEvents(all[..2], views)!.Text);
        Assert.Equal("Hi! I can see your Codex usage now.", engine.ForEvents(all[..1], views)!.Text);
        Assert.Equal("Claude Code looks logged out — run /login.", engine.ForEvents([new LoggedOut(Provider.ClaudeCode)], views)!.Text);
        Assert.Null(engine.ForEvents([], views));
    }

    [Fact]
    public void Event_lines_in_chinese()
    {
        var views = Views((92, 30), (13, 4));
        var engine = Engine("zh-Hant");
        Assert.Equal("注意！Claude 5小時 已超過 90%。", engine.ForEvents([new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], views)!.Text);
        Assert.Equal("Codex 本週 剛到 20%。", engine.ForEvents([new UsageStep(Provider.Codex, "seven_day", 20)], views)!.Text);
        Assert.Equal("Codex 5小時 已重置，額度回滿！🎉", engine.ForEvents([new ResetOccurred(Provider.Codex, "five_hour")], views)!.Text);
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
            var text = engine.Idle(Mood.Chill, views).Text;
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
        Assert.Equal("This week: Codex 55% used, resets Thu 7:30am.", engine.Idle(Mood.Chill, views).Text);

        var pace = Views((30, 75), (20, 55));
        engine.Idle(Mood.Chill, pace);
        engine.Idle(Mood.Chill, pace);
        Assert.Equal("Weekly Claude is at 75% — pace yourself.", engine.Idle(Mood.Chill, pace).Text);
    }

    [Fact]
    public void Weekly_reminder_in_chinese()
    {
        var engine = Engine("zh-Hant");
        var views = Views((30, 40), (20, 10));
        engine.Idle(Mood.Chill, views);
        engine.Idle(Mood.Chill, views);
        Assert.Equal("本週：Claude 已用 40%，週二 19:00 重置。", engine.Idle(Mood.Chill, views).Text);
    }

    [Fact]
    public void Other_lines_only_when_the_other_provider_has_room()
    {
        static HashSet<string> Lines(BubbleEngine engine, Mood mood, IReadOnlyList<ProviderView> views)
        {
            var set = new HashSet<string>();
            for (var i = 0; i < 300; i++)
            {
                var text = engine.Idle(mood, views).Text;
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
        Assert.Equal("Zzz… wake me when you use Claude or Codex.", Engine().Idle(Mood.Sleep, []).Text);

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
    public void Bubble_duration_depends_on_line_count()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), new Bubble(["a"]).Duration);
        Assert.Equal(TimeSpan.FromSeconds(6), new Bubble(["a", "b"]).Duration);
    }
}
