using System.Windows;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Presentation;

/// <param name="WorkAreaPx">Work area in physical pixels (virtual-screen coordinates).</param>
/// <param name="DpiScale">Monitor DPI / 96.</param>
public sealed record MonitorDesc(string DeviceName, Rect WorkAreaPx, bool IsPrimary, double DpiScale);

/// <summary>Anchor-corner-plus-offset placement (<c>docs/settings.md</c> → Position). Pure math.</summary>
public static class Placement
{
    public static Rect PlaceWindow(Anchor anchor, double offsetX, double offsetY, Size window, Rect workArea)
    {
        var right = anchor is Anchor.TopRight or Anchor.BottomRight;
        var bottom = anchor is Anchor.BottomLeft or Anchor.BottomRight;
        var x = right ? workArea.Right - offsetX - window.Width : workArea.Left + offsetX;
        var y = bottom ? workArea.Bottom - offsetY - window.Height : workArea.Top + offsetY;
        x = Math.Max(workArea.Left, Math.Min(x, workArea.Right - window.Width));
        y = Math.Max(workArea.Top, Math.Min(y, workArea.Bottom - window.Height));
        return new Rect(x, y, window.Width, window.Height);
    }

    /// <summary>The corner nearest the window centre, and the window's distance from it.</summary>
    public static (Anchor Anchor, int X, int Y) FromWindowRect(Rect window, Rect workArea)
    {
        var centreX = window.Left + window.Width / 2;
        var centreY = window.Top + window.Height / 2;
        var right = centreX > workArea.Left + workArea.Width / 2;
        var bottom = centreY > workArea.Top + workArea.Height / 2;
        var anchor = (right, bottom) switch
        {
            (false, false) => Anchor.TopLeft,
            (true, false) => Anchor.TopRight,
            (false, true) => Anchor.BottomLeft,
            _ => Anchor.BottomRight,
        };
        var x = right ? workArea.Right - window.Right : window.Left - workArea.Left;
        var y = bottom ? workArea.Bottom - window.Bottom : window.Top - workArea.Top;
        return (anchor, Math.Max(0, (int)Math.Round(x)), Math.Max(0, (int)Math.Round(y)));
    }

    /// <summary>The saved monitor if still present, else the primary.</summary>
    public static MonitorDesc PickMonitor(string? savedDeviceName, IReadOnlyList<MonitorDesc> monitors) =>
        monitors.FirstOrDefault(m => savedDeviceName is not null && string.Equals(m.DeviceName, savedDeviceName, StringComparison.OrdinalIgnoreCase))
        ?? monitors.FirstOrDefault(m => m.IsPrimary)
        ?? monitors[0];

    public static Rect ToDip(Rect px, double scale) => new(px.X / scale, px.Y / scale, px.Width / scale, px.Height / scale);

    public static Rect ToPx(Rect dip, double scale) => new(dip.X * scale, dip.Y * scale, dip.Width * scale, dip.Height * scale);

    /// <summary>The Robot's side in DIPs, so it covers exactly 96 × scale device pixels (spec §4.3).</summary>
    public static double RobotDip(int robotScale, double dpiScale) => 96.0 * robotScale / dpiScale;
}
