using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using QuotaBot.App.Presentation;
using QuotaBot.App.Services;

namespace QuotaBot.App.Views;

/// <summary>
/// The borderless widget: placement by anchor corner plus offset, drag to move, click-through
/// with Ctrl. Content comes from <see cref="WidgetVm"/>.
/// </summary>
public partial class WidgetWindow : Window
{
    private readonly SettingsService _settings;
    private ClickThrough? _clickThrough;
    private IntPtr _hwnd;

    public WidgetWindow(WidgetVm vm, SettingsService settings)
    {
        InitializeComponent();
        _settings = settings;
        DataContext = vm;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _clickThrough = new ClickThrough(_hwnd);
            ApplySettings();
        };
        SizeChanged += (_, _) => Reposition();
        DpiChanged += (_, _) => Reposition();
        MouseLeftButtonDown += OnMouseDown;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
    }

    /// <summary>Current monitor DPI scale (device px per DIP).</summary>
    public double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>Window-level settings: topmost, click-through, and a re-place (the View may have changed size).</summary>
    public void ApplySettings()
    {
        var s = _settings.Current;
        Topmost = s.AlwaysOnTop;
        _clickThrough?.SetEnabled(s.ClickThrough);
        Reposition();
    }

    public void ShowAndActivate()
    {
        Show();
        Activate();
        Reposition();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Reposition);

    /// <summary>Puts the window at its anchor corner plus offset on the saved monitor (or the primary).</summary>
    public void Reposition()
    {
        if (_hwnd == IntPtr.Zero || ActualWidth <= 0)
            return;
        var monitors = MonitorInfo.All();
        if (monitors.Count == 0)
            return;
        var placement = _settings.Current.Placement;
        var monitor = Placement.PickMonitor(placement.Monitor, monitors);
        var workDip = Placement.ToDip(monitor.WorkAreaPx, monitor.DpiScale);
        var rect = Placement.PlaceWindow(placement.Anchor, placement.OffsetX, placement.OffsetY,
            new Size(ActualWidth, ActualHeight), workDip);
        var px = Placement.ToPx(rect, monitor.DpiScale);
        MonitorInfo.MoveWindowPx(_hwnd, px.X, px.Y);
    }

    /// <summary>Movement (device px) below which a press-and-release counts as a click, not a drag.</summary>
    private const double ClickSlopPx = 4;

    /// <summary>Raised after a left press-and-release that did not move the window.</summary>
    public event Action? Clicked;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var before = _hwnd == IntPtr.Zero ? Rect.Empty : MonitorInfo.WindowRectPx(_hwnd);
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (!before.IsEmpty)
        {
            var after = MonitorInfo.WindowRectPx(_hwnd);
            if (Math.Abs(after.X - before.X) < ClickSlopPx && Math.Abs(after.Y - before.Y) < ClickSlopPx)
            {
                Clicked?.Invoke();
                return;
            }
        }

        if (MonitorInfo.ForWindow(_hwnd) is not { } monitor)
            return;
        var windowDip = Placement.ToDip(MonitorInfo.WindowRectPx(_hwnd), monitor.DpiScale);
        var workDip = Placement.ToDip(monitor.WorkAreaPx, monitor.DpiScale);
        var (anchor, x, y) = Placement.FromWindowRect(windowDip, workDip);
        var current = _settings.Current.Placement;
        var sameMonitor = current.Monitor == monitor.DeviceName || (current.Monitor is null && monitor.IsPrimary);
        if (sameMonitor && current.Anchor == anchor && current.OffsetX == x && current.OffsetY == y)
            return; // a plain click, not a move
        Log.Info($"widget moved: monitor={monitor.DeviceName} anchor={anchor} offset={x},{y}");
        _settings.Update(s =>
        {
            s.Placement.Monitor = monitor.DeviceName;
            s.Placement.Anchor = anchor;
            s.Placement.OffsetX = x;
            s.Placement.OffsetY = y;
        });
    }
}
