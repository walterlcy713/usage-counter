using System.Windows;
using QuotaBot.App.Presentation;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Tests;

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

    [Theory]
    [InlineData(1, 1.0, 96)]
    [InlineData(1, 1.25, 76.8)]
    [InlineData(1, 1.5, 64)]
    [InlineData(2, 1.5, 128)]
    [InlineData(1, 2.0, 48)]
    [InlineData(2, 2.0, 96)]
    [InlineData(2, 1.25, 153.6)]
    [InlineData(2, 1.0, 192)]
    public void Robot_is_sized_in_device_pixels(int scale, double dpi, double expectedDip) =>
        Assert.Equal(expectedDip, Placement.RobotDip(scale, dpi), 6);
}
