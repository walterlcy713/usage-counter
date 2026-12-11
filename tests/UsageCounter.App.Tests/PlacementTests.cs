using System.Windows;
using UsageCounter.App.Presentation;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Tests;

public sealed class PlacementTests
{
    private static readonly Rect Work = new(0, 0, 1920, 1040);
    private static readonly Size Win = new(200, 100);

    [Theory]
    [InlineData(Anchor.TopLeft, 24, 24)]
    [InlineData(Anchor.TopRight, 1920 - 24 - 200, 24)]
    [InlineData(Anchor.BottomLeft, 24, 1040 - 24 - 100)]
    [InlineData(Anchor.BottomRight, 1920 - 24 - 200, 1040 - 24 - 100)]
    public void Places_at_anchor_corner(Anchor anchor, double x, double y) =>
        Assert.Equal(new Rect(x, y, 200, 100), Placement.PlaceWindow(anchor, 24, 24, Win, Work));

    [Fact]
    public void Clamps_inside_work_area()
    {
        Assert.Equal(new Rect(1720, 0, 200, 100), Placement.PlaceWindow(Anchor.TopLeft, 5000, -30, Win, Work));
        var offsetWork = new Rect(1920, 100, 800, 600);
        Assert.Equal(new Rect(1920, 100, 200, 100), Placement.PlaceWindow(Anchor.BottomRight, 9999, 9999, Win, offsetWork));
    }

    [Fact]
    public void Round_trips_anchor_and_offset()
    {
        foreach (var anchor in Enum.GetValues<Anchor>())
        {
            var rect = Placement.PlaceWindow(anchor, 40, 60, Win, Work);
            Assert.Equal((anchor, 40, 60), Placement.FromWindowRect(rect, Work));
        }
    }

    [Theory]
    [InlineData(100, 100, Anchor.TopLeft)]
    [InlineData(1500, 100, Anchor.TopRight)]
    [InlineData(100, 800, Anchor.BottomLeft)]
    [InlineData(1500, 800, Anchor.BottomRight)]
    public void Nearest_corner_on_drop(double x, double y, Anchor expected) =>
        Assert.Equal(expected, Placement.FromWindowRect(new Rect(x, y, 200, 100), Work).Anchor);

    [Fact]
    public void Offsets_are_never_negative()
    {
        var (_, x, y) = Placement.FromWindowRect(new Rect(-50, -20, 200, 100), Work);
        Assert.Equal((0, 0), (x, y));
    }

    [Fact]
    public void Missing_monitor_falls_back_to_primary()
    {
        MonitorDesc[] monitors =
        [
            new(@"\\.\DISPLAY2", new Rect(1920, 0, 2560, 1400), false, 1.5),
            new(@"\\.\DISPLAY1", new Rect(0, 0, 1920, 1040), true, 1.0),
        ];
        Assert.Equal(@"\\.\DISPLAY2", Placement.PickMonitor(@"\\.\DISPLAY2", monitors).DeviceName);
        Assert.Equal(@"\\.\DISPLAY1", Placement.PickMonitor(@"\\.\DISPLAY9", monitors).DeviceName);
        Assert.Equal(@"\\.\DISPLAY1", Placement.PickMonitor(null, monitors).DeviceName);
    }

    [Theory]
    [InlineData(1.0, 1920, 1040)]
    [InlineData(1.25, 1536, 832)]
    [InlineData(1.5, 1280, 693.3333333333334)]
    public void Work_area_converts_to_dips(double scale, double w, double h)
    {
        var dip = Placement.ToDip(new Rect(0, 0, 1920, 1040), scale);
        Assert.Equal(w, dip.Width, 6);
        Assert.Equal(h, dip.Height, 6);
        var px = Placement.ToPx(dip, scale);
        Assert.Equal(1920, px.Width, 6);
        Assert.Equal(1040, px.Height, 6);
    }

    [Fact]
    public void Should_expand_up_near_bottom_and_down_near_top()
    {
        var work = new Rect(0, 0, 1920, 1040);

        Assert.False(Placement.ShouldExpandUp(Anchor.TopRight, offsetY: 24, collapsedHeight: 46, work));
        Assert.True(Placement.ShouldExpandUp(Anchor.BottomRight, offsetY: 24, collapsedHeight: 46, work));
        Assert.True(Placement.ShouldExpandUp(Anchor.BottomLeft, offsetY: 12, collapsedHeight: 46, work));

        // Top anchor dragged/edited near the bottom edge still expands upward so it doesn't hit the taskbar.
        Assert.True(Placement.ShouldExpandUp(Anchor.TopLeft, offsetY: 960, collapsedHeight: 46, work));
        // Bottom anchor near the very top edge falls back to downward expansion.
        Assert.False(Placement.ShouldExpandUp(Anchor.BottomLeft, offsetY: 970, collapsedHeight: 46, work));
    }

    [Fact]
    public void Place_widget_keeps_strip_coordinates_fixed_during_upward_and_downward_expansion()
    {
        var work = new Rect(0, 0, 1920, 1040);
        const double collapsedH = 46;
        const double expandedH = 92;

        // Bottom-anchored: detail opens upward above strip; window bottom stays fixed so strip stays at [970..1016].
        var bottomCollapsed = Placement.PlaceWidget(Anchor.BottomLeft, 16, 24, new Size(500, collapsedH), collapsedH, expandUp: true, work);
        var bottomExpanded = Placement.PlaceWidget(Anchor.BottomLeft, 16, 24, new Size(500, expandedH), collapsedH, expandUp: true, work);
        Assert.Equal(bottomCollapsed.Bottom, bottomExpanded.Bottom, 6);
        Assert.Equal(bottomCollapsed.Top, bottomExpanded.Bottom - collapsedH, 6);

        // Top-anchored: detail opens downward below strip; window top stays fixed so strip stays at [24..70].
        var topCollapsed = Placement.PlaceWidget(Anchor.TopRight, 24, 24, new Size(500, collapsedH), collapsedH, expandUp: false, work);
        var topExpanded = Placement.PlaceWidget(Anchor.TopRight, 24, 24, new Size(500, expandedH), collapsedH, expandUp: false, work);
        Assert.Equal(topCollapsed.Top, topExpanded.Top, 6);
        Assert.Equal(topCollapsed.Right, topExpanded.Right, 6);
    }
}
