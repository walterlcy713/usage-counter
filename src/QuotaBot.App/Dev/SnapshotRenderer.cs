using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuotaBot.App.Localization;
using QuotaBot.App.Presentation;
using QuotaBot.App.Views;
using QuotaBot.Core.Settings;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;
using Window = QuotaBot.Core.Usage.Window;

namespace QuotaBot.App.Dev;

/// <summary>
/// <c>--render-snapshots &lt;dir&gt;</c>: renders the prototype scenarios × {strip, card} × {dark, light}
/// × {en, zh-Hant} off-screen at 96 DPI. Must run on the App's STA UI thread.
/// </summary>
internal static class SnapshotRenderer
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));
    private static readonly Color DarkBackdrop = Color.FromRgb(0x20, 0x3A, 0x43);
    private static readonly Color LightBackdrop = Color.FromRgb(0xCF, 0xDE, 0xF3);

    private sealed record Win(string Id, double Used, TimeSpan ResetIn);

    /// <param name="Claude">Null: Claude Code is Connected but logged out with no Snapshot (notice-only block).</param>
    private sealed record Scenario(string Name, TimeSpan ClaudeAgo, Win[]? Claude, TimeSpan CodexAgo, Win[]? Codex);

    private static TimeSpan M(int minutes) => TimeSpan.FromMinutes(minutes);
    private static TimeSpan H(int hours, int minutes = 0) => new(hours, minutes, 0);
    private static TimeSpan D(int days, int hours = 0) => new(days, hours, 0, 0);

    private static readonly Scenario[] Scenarios =
    [
        new("normal-day", M(4), [new("five_hour", 22, H(3, 40)), new("seven_day", 23, D(2, 14))],
            M(12), [new("five_hour", 13, H(4, 10)), new("seven_day", 4, D(6))]),
        new("busy-afternoon", M(2), [new("five_hour", 64, H(1, 5)), new("seven_day", 47, D(2))],
            M(20), [new("five_hour", 55, H(2, 30)), new("seven_day", 31, D(4))]),
        new("about-to-hit-limit", M(1), [new("five_hour", 92, M(38)), new("seven_day", 81, D(1, 3))],
            M(6), [new("five_hour", 85, H(1, 50)), new("seven_day", 40, D(3))]),
        new("past-reset", M(95), [new("five_hour", 70, -M(12)), new("seven_day", 52, D(3))],
            M(8), [new("five_hour", 18, H(3)), new("seven_day", 9, D(5))]),
        new("codex-pro-no-5h", M(3), [new("five_hour", 35, H(2)), new("seven_day", 28, D(4))],
            M(9), [new("seven_day", 23, D(5, 2))]),
        new("codex-stale", M(5), [new("five_hour", 41, H(2, 20)), new("seven_day", 33, D(2))],
            M(75), [new("five_hour", 26, H(1, 15)), new("seven_day", 12, D(5))]),
        new("claude-only-max", M(7),
            [new("five_hour", 48, H(3)), new("seven_day", 61, D(2, 6)), new("seven_day_sonnet", 72, D(2, 6))],
            TimeSpan.Zero, null),
        new("claude-logged-out", TimeSpan.Zero, null,
            M(12), [new("five_hour", 13, H(4, 10)), new("seven_day", 4, D(6))]),
    ];

    public static int Render(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var count = 0;
        foreach (var scenario in Scenarios)
        {
            var views = Views(scenario);
            foreach (var lang in new[] { "en", "zh-Hant" })
            {
                var loc = new Loc();
                loc.SetLanguage(lang);
                var providers = ProviderVm.Build(loc, views, Now,
                    noticeOnly: scenario.Claude is null ? [Provider.ClaudeCode] : null);
                foreach (var view in new[] { View.Strip, View.Card })
                {
                    foreach (var dark in new[] { true, false })
                    {
                        var vm = new WidgetVm();
                        vm.Set(providers, view, dark, 85, loc["NotConnected"], 96);
                        var name = $"{scenario.Name}-{view.ToString().ToLowerInvariant()}-{(dark ? "dark" : "light")}-{lang}.png";
                        RenderPng(vm, dark ? DarkBackdrop : LightBackdrop, Path.Combine(outputDir, name));
                        count++;
                    }
                }
            }
        }
        count += RenderRobot(outputDir);
        count += RenderClaudeReminders(outputDir);
        return count;
    }

    /// <summary>
    /// Decision 020: polling off with a 5-hour-old Claude Snapshot (Card and Strip), Claude Connected with no
    /// Snapshot (Card), the consent dialog, and the Robot's reminder Bubble.
    /// </summary>
    private static int RenderClaudeReminders(string outputDir)
    {
        var codex = new Win[] { new("five_hour", 13, H(4, 10)), new("seven_day", 4, D(6)) };
        var stale = Views(new Scenario("claude-stale", H(5), [new("five_hour", 22, -M(40)), new("seven_day", 23, D(2, 14))], M(12), codex));
        var noData = Views(new Scenario("claude-no-data", TimeSpan.Zero, null, M(12), codex));
        var reminding = new ClaudeExtras(Shown: true, Remind: true, NoticeKey: null);
        var count = 0;
        foreach (var lang in new[] { "en", "zh-Hant" })
        {
            var loc = new Loc();
            loc.SetLanguage(lang);
            foreach (var dark in new[] { true, false })
            {
                var theme = dark ? "dark" : "light";
                var backdrop = dark ? DarkBackdrop : LightBackdrop;
                foreach (var view in new[] { View.Card, View.Strip })
                {
                    var vm = new WidgetVm();
                    vm.Set(ProviderVm.Build(loc, stale, Now, claude: reminding), view, dark, 85, loc["NotConnected"], 96);
                    RenderPng(vm, backdrop, Path.Combine(outputDir, $"claude-stale-hint-{view.ToString().ToLowerInvariant()}-{theme}-{lang}.png"));
                    count++;
                }
                var noDataVm = new WidgetVm();
                noDataVm.Set(ProviderVm.Build(loc, noData, Now, claude: reminding), View.Card, dark, 85, loc["NotConnected"], 96);
                RenderPng(noDataVm, backdrop, Path.Combine(outputDir, $"claude-no-data-card-{theme}-{lang}.png"));
                count++;

                // Polling on, first poll not back yet: "Waiting for Claude usage…", no link.
                var waitingVm = new WidgetVm();
                waitingVm.Set(ProviderVm.Build(loc, noData, Now, claude: new ClaudeExtras(Shown: true, Remind: false, NoticeKey: null)),
                    View.Card, dark, 85, loc["NotConnected"], 96);
                RenderPng(waitingVm, backdrop, Path.Combine(outputDir, $"claude-no-data-polling-on-card-{theme}-{lang}.png"));
                count++;
            }

            var dialog = new PollingConsentWindow(loc, dark: true, pollMinutes: 15).DetachContent();
            RenderElement(new Border { Background = new SolidColorBrush(DarkBackdrop), Padding = new Thickness(16), Child = dialog },
                Path.Combine(outputDir, $"consent-dialog-{lang}.png"));
            count++;

            var engine = new BubbleEngine(loc, () => Now, new Random(1));
            var robot = new RobotView { RobotSize = Placement.RobotDip(1, 1.0) };
            robot.SetFrame(RobotSprites.LoadDefault().Get(new RobotFrame("idle_chill", null, 0)));
            robot.ShowBubble(engine.PollingHint(Now - H(5)).Text);
            RenderElement(new Border { Background = new SolidColorBrush(DarkBackdrop), Padding = new Thickness(16), Child = robot },
                Path.Combine(outputDir, $"robot-polling-hint-{lang}.png"));
            count++;
        }
        return count;
    }

    /// <summary>
    /// One frame per animation and mood variant (the last frame for <c>hover</c>, the middle one otherwise) at
    /// 1× and 2×, plus the Robot View with an AlertCrossed Bubble and with the 3-line hover summary in each
    /// language on the dark backdrop.
    /// </summary>
    private static int RenderRobot(string outputDir)
    {
        var sprites = RobotSprites.LoadDefault();
        var count = 0;
        foreach (var (name, animation) in sprites.Manifest.Animations)
        {
            var frameIndex = name == "hover" ? animation.Frames - 1 : animation.Frames / 2;
            foreach (var variant in new string?[] { null }.Concat(animation.MoodVariants))
            {
                var frame = sprites.Get(new RobotFrame(name, variant, frameIndex));
                foreach (var scale in new[] { 1, 2 })
                {
                    var image = new Image { Source = frame, Width = 96 * scale, Height = 96 * scale, Stretch = Stretch.Fill };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                    var file = $"robot-{name}{(variant is null ? "" : "@" + variant)}-{scale}x.png";
                    RenderElement(image, Path.Combine(outputDir, file));
                    count++;
                }
            }
        }

        var scenario = Scenarios.Single(s => s.Name == "about-to-hit-limit");
        var views = Views(scenario);
        foreach (var lang in new[] { "en", "zh-Hant" })
        {
            var loc = new Loc();
            loc.SetLanguage(lang);
            var engine = new BubbleEngine(loc, () => Now, new Random(1));
            var bubble = engine.ForEvents([new AlertCrossed(Provider.ClaudeCode, "five_hour", 90)], views, [Provider.ClaudeCode, Provider.Codex])!;
            var robot = new RobotView { RobotSize = Placement.RobotDip(1, 1.0) };
            robot.SetFrame(sprites.Get(new RobotFrame("alert", null, 2)));
            robot.ShowBubble(bubble.Text);
            var root = new Border { Background = new SolidColorBrush(DarkBackdrop), Padding = new Thickness(16), Child = robot };
            RenderElement(root, Path.Combine(outputDir, $"robot-bubble-{lang}.png"));
            count++;

            // The worst-case hover summary: two Providers plus the stale Codex line.
            var hover = engine.Hover(Views(Scenarios.Single(s => s.Name == "codex-stale")));
            var hoverRobot = new RobotView { RobotSize = Placement.RobotDip(1, 1.0) };
            hoverRobot.SetFrame(sprites.Get(new RobotFrame("hover", null, 3)));
            hoverRobot.ShowBubble(hover.Text);
            RenderElement(new Border { Background = new SolidColorBrush(DarkBackdrop), Padding = new Thickness(16), Child = hoverRobot },
                Path.Combine(outputDir, $"robot-hover-summary-{lang}.png"));
            count++;
        }
        return count;
    }

    private static IReadOnlyList<ProviderView> Views(Scenario scenario)
    {
        var tracker = new UsageTracker(90);
        if (scenario.Claude is { } claude)
        {
            tracker.Apply(new Snapshot(Provider.ClaudeCode, Now - scenario.ClaudeAgo, SnapshotSource.ClaudeUsageCache,
                claude.Select(w => new Window(w.Id, w.Used, Now + w.ResetIn, Window.KnownLength(w.Id))).ToList()), Now);
        }
        if (scenario.Codex is { } codex)
        {
            tracker.Apply(new Snapshot(Provider.Codex, Now - scenario.CodexAgo, SnapshotSource.CodexRollout,
                codex.Select(w => new Window(w.Id, w.Used, Now + w.ResetIn, w.Id == "five_hour" ? 300 : 10080)).ToList()), Now);
        }
        return tracker.Views(Now, [Provider.ClaudeCode, Provider.Codex]);
    }

    private static void RenderPng(WidgetVm vm, Color backdrop, string path) =>
        RenderElement(new Border
        {
            Background = new SolidColorBrush(backdrop),
            Padding = new Thickness(16),
            Child = new PanelView { DataContext = vm },
        }, path);

    private static void RenderElement(FrameworkElement root, string path)
    {
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        // Let bindings and item containers settle before rendering.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        var width = (int)Math.Ceiling(root.ActualWidth);
        var height = (int)Math.Ceiling(root.ActualHeight);
        var bitmap = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
