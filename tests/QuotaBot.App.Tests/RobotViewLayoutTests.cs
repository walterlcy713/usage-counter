using System.Windows;
using QuotaBot.App.Views;

namespace QuotaBot.App.Tests;

public sealed class RobotViewLayoutTests
{
    /// <summary>
    /// The longest hover summaries: each hover line uses the Provider's Strip Window (general Windows only, so
    /// the longest label is "Week"/"本週"), the longest durations, and the stale Codex line.
    /// </summary>
    public static TheoryData<string> WorstCase => new()
    {
        "Claude Week 100% · resets in 6d 23h\nCodex Week 100% · resets in 6d 23h\nCodex seen 6d 23h ago — other devices may be missing",
        "Claude 本週 100% · 6日23小時後重置\nCodex 本週 100% · 6日23小時後重置\nCodex 6日23小時前更新，其他裝置的用量可能未計入",
    };

    [Theory]
    [MemberData(nameof(WorstCase))]
    public void Worst_case_hover_bubble_fits_the_band(string text) => StaThread.Run(() =>
    {
        foreach (var size in new[] { 48.0, 96.0, 192.0 })
        {
            var view = new RobotView { RobotSize = size };
            view.ShowBubble(text);
            view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();

            var bubble = view.BubbleElement;
            var top = bubble.TranslatePoint(new Point(0, 0), view).Y;
            Assert.True(top >= 0, $"bubble top {top} at robot {size}");
            Assert.True(bubble.ActualHeight <= RobotView.BubbleBand, $"bubble height {bubble.ActualHeight}");
            Assert.True(bubble.ActualWidth <= view.ActualWidth);
            Assert.Equal(104, RobotView.BubbleBand);
            Assert.Equal(Math.Max(size, 280), view.ActualWidth);
        }
    });
}
