using QuotaBot.App.Presentation;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Tests;

public sealed class RobotAnimatorTests
{
    private const string Json = """
        {
          "frameSize": 96, "fps": 8,
          "animations": {
            "idle_chill": { "frames": 6, "loop": true },
            "idle_sweat": { "frames": 6, "loop": true },
            "idle_panic": { "frames": 6, "loop": true },
            "sleep": { "frames": 4, "loop": true },
            "hover": { "frames": 4, "loop": false, "holdLast": true, "moodVariants": ["idle_sweat", "idle_panic"] },
            "click": { "frames": 8, "loop": false },
            "talk": { "frames": 4, "loop": true, "moodVariants": ["idle_sweat", "idle_panic"] },
            "celebrate": { "frames": 8, "loop": false },
            "alert": { "frames": 6, "loop": false }
          }
        }
        """;

    private static RobotAnimator New(Mood mood = Mood.Chill) => new(RobotManifest.Parse(Json)) { Mood = mood };

    private static RobotFrame TickN(RobotAnimator a, int n)
    {
        RobotFrame f = a.Current;
        for (var i = 0; i < n; i++)
            f = a.Tick();
        return f;
    }

    [Fact]
    public void Manifest_parses_animations_and_variants()
    {
        var m = RobotManifest.Parse(Json);
        Assert.Equal(96, m.FrameSize);
        Assert.Equal(8, m.Fps);
        Assert.Equal(9, m.Animations.Count);
        Assert.True(m.Animations["hover"].HoldLast);
        Assert.Equal(["idle_sweat", "idle_panic"], m.Animations["talk"].MoodVariants);
        Assert.False(m.Animations["click"].Loop);
    }

    [Fact]
    public void Ticks_every_125_ms_at_8_fps() =>
        Assert.Equal(TimeSpan.FromMilliseconds(125), New().TickInterval);

    [Theory]
    [InlineData(Mood.Chill, "idle_chill")]
    [InlineData(Mood.Sweat, "idle_sweat")]
    [InlineData(Mood.Panic, "idle_panic")]
    [InlineData(Mood.Sleep, "sleep")]
    public void Mood_picks_the_loop(Mood mood, string expected)
    {
        var f = New(mood).Tick();
        Assert.Equal(expected, f.Animation);
        Assert.Null(f.Variant);
        Assert.Equal(0, f.Frame);
    }

    [Fact]
    public void Loop_wraps_around()
    {
        var a = New();
        Assert.Equal(5, TickN(a, 6).Frame);
        Assert.Equal(0, a.Tick().Frame);
        Assert.Equal("idle_chill", a.Current.Animation);
    }

    [Fact]
    public void Mood_change_mid_loop_restarts_at_frame_0()
    {
        var a = New();
        TickN(a, 3);
        a.Mood = Mood.Panic;
        var f = a.Tick();
        Assert.Equal(("idle_panic", 0), (f.Animation, f.Frame));
    }

    [Fact]
    public void Talk_beats_the_mood_loop_while_bubble_visible()
    {
        var a = New(Mood.Sweat);
        a.BubbleVisible = true;
        var f = a.Tick();
        Assert.Equal(("talk", "idle_sweat", 0), (f.Animation, f.Variant, f.Frame));
        a.BubbleVisible = false;
        Assert.Equal("idle_sweat", a.Tick().Animation);
    }

    [Theory]
    [InlineData(Mood.Chill, null)]
    [InlineData(Mood.Sleep, null)]
    [InlineData(Mood.Sweat, "idle_sweat")]
    [InlineData(Mood.Panic, "idle_panic")]
    public void Hover_and_talk_use_mood_variants(Mood mood, string? variant)
    {
        var a = New(mood);
        a.Hovered = true;
        Assert.Equal(("hover", variant), (a.Tick().Animation, a.Current.Variant));
        a.Hovered = false;
        a.BubbleVisible = true;
        Assert.Equal(("talk", variant), (a.Tick().Animation, a.Current.Variant));
    }

    [Fact]
    public void Hover_plays_once_then_holds_last_frame_until_leave()
    {
        var a = New();
        a.BubbleVisible = true;
        a.Hovered = true;
        Assert.Equal(("hover", 3), (TickN(a, 4).Animation, a.Current.Frame));
        Assert.Equal(("hover", 3), (TickN(a, 10).Animation, a.Current.Frame));
        a.Hovered = false;
        Assert.Equal("talk", a.Tick().Animation);
    }

    [Fact]
    public void One_shot_beats_hover_then_returns_to_the_loop()
    {
        var a = New();
        a.Hovered = true;
        TickN(a, 2);
        a.Play("click");
        Assert.Equal(("click", 0), (a.Tick().Animation, a.Current.Frame));
        Assert.Equal(("click", 7), (TickN(a, 7).Animation, a.Current.Frame));
        Assert.Equal("hover", a.Tick().Animation);
        a.Hovered = false;
        a.Play("click");
        TickN(a, 8);
        Assert.Equal(("idle_chill", 0), (a.Tick().Animation, a.Current.Frame));
    }

    [Fact]
    public void Click_never_interrupts_alert_or_celebrate_but_they_replace_anything()
    {
        var a = New();
        a.Play("alert");
        a.Tick();
        a.Play("click");
        Assert.Equal(("alert", 1), (a.Tick().Animation, a.Current.Frame));
        a.Play("celebrate");
        Assert.Equal(("celebrate", 0), (a.Tick().Animation, a.Current.Frame));
        a.Play("alert");
        Assert.Equal(("alert", 0), (a.Tick().Animation, a.Current.Frame));

        var b = New();
        b.Play("click");
        b.Tick();
        b.Play("click");
        Assert.Equal(1, b.Tick().Frame);
        b.Play("alert");
        Assert.Equal("alert", b.Tick().Animation);
    }

    [Fact]
    public void Unknown_animation_is_ignored()
    {
        var a = New();
        a.Play("dance");
        Assert.Equal("idle_chill", a.Tick().Animation);
    }

    [Fact]
    public void Events_map_to_one_shots()
    {
        Assert.Equal("alert", RobotAnimator.OneShotFor([new ResetOccurred(Provider.Codex, "five_hour"), new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], [Provider.ClaudeCode, Provider.Codex]));
        Assert.Equal("celebrate", RobotAnimator.OneShotFor([new UsageStep(Provider.Codex, "five_hour", 20), new ResetOccurred(Provider.Codex, "five_hour")], [Provider.ClaudeCode, Provider.Codex]));
        Assert.Null(RobotAnimator.OneShotFor([new Connected(Provider.Codex)], [Provider.ClaudeCode, Provider.Codex]));
    }

    // ---------------- B4: behaviour follows the manifest flags ----------------

    private const string Flipped = """
        {
          "frameSize": 96, "fps": 8,
          "animations": {
            "idle_chill": { "frames": 6, "loop": true },
            "idle_sweat": { "frames": 6, "loop": true },
            "idle_panic": { "frames": 6, "loop": true },
            "sleep": { "frames": 4, "loop": true },
            "hover": { "frames": 3, "loop": false, "holdLast": false },
            "click": { "frames": 3, "loop": false, "holdLast": true },
            "talk": { "frames": 2, "loop": false },
            "celebrate": { "frames": 8, "loop": false },
            "alert": { "frames": 6, "loop": false }
          }
        }
        """;

    [Fact]
    public void Hover_without_hold_last_plays_once_then_returns_to_the_loop_while_hovered()
    {
        var a = new RobotAnimator(RobotManifest.Parse(Flipped));
        a.Hovered = true;
        Assert.Equal(("hover", 2), (TickN(a, 3).Animation, a.Current.Frame));
        Assert.Equal(("idle_chill", 0), (a.Tick().Animation, a.Current.Frame));
        Assert.Equal("idle_chill", TickN(a, 5).Animation);
    }

    [Fact]
    public void Non_looping_talk_plays_once_then_falls_back_to_the_mood_loop()
    {
        var a = new RobotAnimator(RobotManifest.Parse(Flipped));
        a.BubbleVisible = true;
        Assert.Equal(("talk", 1), (TickN(a, 2).Animation, a.Current.Frame));
        Assert.Equal("idle_chill", a.Tick().Animation);
    }

    [Fact]
    public void A_one_shot_ends_after_its_frames_even_with_hold_last()
    {
        var a = new RobotAnimator(RobotManifest.Parse(Flipped));
        a.Play("click");
        Assert.Equal(("click", 2), (TickN(a, 3).Animation, a.Current.Frame));
        Assert.Equal("idle_chill", a.Tick().Animation);
    }

    [Fact]
    public void A_looping_animation_loops_while_its_condition_lasts()
    {
        var a = New();
        a.BubbleVisible = true;
        Assert.Equal(("talk", 3), (TickN(a, 4).Animation, a.Current.Frame));
        Assert.Equal(("talk", 0), (a.Tick().Animation, a.Current.Frame));
    }
}
