using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UsageCounter.App.Localization;
using UsageCounter.App.Presentation;
using UsageCounter.App.Views;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;
using Window = UsageCounter.Core.Usage.Window;

namespace UsageCounter.App.Dev;

/// <summary>
/// <c>--render-snapshots &lt;dir&gt;</c>: renders the compact concentric dual-ring widget scenarios
/// (collapsed and hover-expanded) × {dark, light} × {en, zh-Hant} off-screen at 96 DPI.
/// </summary>
internal static class SnapshotRenderer
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));
    private static readonly Color DarkBackdrop = Color.FromRgb(0x20, 0x3A, 0x43);
    private static readonly Color LightBackdrop = Color.FromRgb(0xCF, 0xDE, 0xF3);

    private sealed record Win(string Id, double Used, TimeSpan ResetIn);

    private sealed record Scenario(string Name, TimeSpan ClaudeAgo, Win[]? Claude, TimeSpan CodexAgo, Win[]? Codex,
        Win[]? AgyGemini = null, Win[]? AgyClaude = null);

    private static TimeSpan M(int minutes) => TimeSpan.FromMinutes(minutes);
    private static TimeSpan H(int hours, int minutes = 0) => new(hours, minutes, 0);
    private static TimeSpan D(int days, int hours = 0) => new(days, hours, 0, 0);

    private static readonly Scenario[] Scenarios =
    [
        new("normal-day", M(4), [new("five_hour", 22, H(3, 40)), new("seven_day", 23, D(2, 14))],
            M(12), [new("five_hour", 13, H(4, 10)), new("seven_day", 4, D(6))]),
        new("about-to-hit-limit", M(1), [new("five_hour", 92, M(38)), new("seven_day", 81, D(1, 3))],
            M(6), [new("five_hour", 85, H(1, 50)), new("seven_day", 40, D(3))]),
        new("codex-pro-no-5h", M(3), [new("five_hour", 35, H(2)), new("seven_day", 28, D(4))],
            M(9), [new("seven_day", 23, D(5, 2))]),
        new("claude-only-max", M(7),
            [new("five_hour", 48, H(3)), new("seven_day", 61, D(2, 6)), new("seven_day_sonnet", 72, D(2, 6))],
            TimeSpan.Zero, null),
        new("all-four-providers", M(4), [new("five_hour", 22, H(3, 40)), new("seven_day", 23, D(2, 14))],
            M(12), [new("five_hour", 13, H(4, 10)), new("seven_day", 4, D(6))],
            [new("five_hour", 18, H(4, 45)), new("seven_day", 10, D(6, 23))],
            [new("five_hour", 82, H(2, 15)), new("seven_day", 35, D(5, 8))]),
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
                foreach (var dark in new[] { true, false })
                {
                    var theme = dark ? "dark" : "light";
                    var backdrop = dark ? DarkBackdrop : LightBackdrop;

                    var vm = new WidgetVm();
                    vm.Set(providers, dark, 85, loc["NotConnected"]);
                    RenderPng(vm, backdrop, Path.Combine(outputDir, $"{scenario.Name}-{theme}-{lang}.png"));
                    count++;

                    if (providers.Count > 0)
                    {
                        var hoverDownVm = new WidgetVm();
                        hoverDownVm.Set(providers, dark, 85, loc["NotConnected"]);
                        hoverDownVm.SetExpandUp(false);
                        hoverDownVm.SetHovered(providers[^1]);
                        RenderPng(hoverDownVm, backdrop, Path.Combine(outputDir, $"{scenario.Name}-hover-down-{theme}-{lang}.png"));
                        count++;

                        var hoverUpVm = new WidgetVm();
                        hoverUpVm.Set(providers, dark, 85, loc["NotConnected"]);
                        hoverUpVm.SetExpandUp(true);
                        hoverUpVm.SetHovered(providers[^1]);
                        RenderPng(hoverUpVm, backdrop, Path.Combine(outputDir, $"{scenario.Name}-hover-up-{theme}-{lang}.png"));
                        count++;
                    }
                }
            }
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
        if (scenario.AgyGemini is { } agyGemini)
        {
            tracker.Apply(new Snapshot(Provider.AntigravityGemini, Now - M(1), SnapshotSource.AntigravityUsageCommand,
                agyGemini.Select(w => new Window(w.Id, w.Used, Now + w.ResetIn, Window.KnownLength(w.Id))).ToList()), Now);
        }
        if (scenario.AgyClaude is { } agyClaude)
        {
            tracker.Apply(new Snapshot(Provider.AntigravityClaude, Now - M(1), SnapshotSource.AntigravityUsageCommand,
                agyClaude.Select(w => new Window(w.Id, w.Used, Now + w.ResetIn, Window.KnownLength(w.Id))).ToList()), Now);
        }
        return tracker.Views(Now, Enum.GetValues<Provider>());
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
