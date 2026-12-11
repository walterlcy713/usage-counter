using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using UsageCounter.App.Presentation;
using UsageCounter.App.Services;

namespace UsageCounter.App.Views;

/// <summary>
/// The borderless widget: placement by anchor corner plus offset, atomic Win32 upward/downward hover resize
/// so the strip row never shifts on screen, drag to move, click-through with Ctrl.
/// </summary>
public partial class WidgetWindow : Window
{
    private const int WmWindowPosChanging = 0x0046;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const double ClickSlopPx = 4;

    private readonly WidgetVm _vm;
    private readonly SettingsService _settings;
    private ClickThrough? _clickThrough;
    private IntPtr _hwnd;
    private bool _dragging;
    private bool _inPosChanging;

    public WidgetWindow(WidgetVm vm, SettingsService settings)
    {
        InitializeComponent();
        _vm = vm;
        _settings = settings;
        DataContext = vm;
        Panel.ResolveExpandUp = ComputeExpandUp;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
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

    public void ApplySettings()
    {
        var s = _settings.Current;
        Topmost = s.AlwaysOnTop;
        _clickThrough?.SetEnabled(s.ClickThrough);
        _vm.SetExpandUp(ComputeExpandUp());
        Reposition();
    }

    public void ShowAndActivate()
    {
        Show();
        Activate();
        Reposition();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Reposition);

    private bool ComputeExpandUp()
    {
        var monitors = MonitorInfo.All();
        if (monitors.Count == 0)
            return false;
        var placement = _settings.Current.Placement;
        var monitor = Placement.PickMonitor(placement.Monitor, monitors);
        var workDip = Placement.ToDip(monitor.WorkAreaPx, monitor.DpiScale);
        var collapsedDip = Panel.CollapsedHeightDip > 0 ? Panel.CollapsedHeightDip : 46;
        return Placement.ShouldExpandUp(placement.Anchor, placement.OffsetY, collapsedDip, workDip);
    }

    /// <summary>Puts the window at its anchor corner plus offset, keeping the strip row fixed when expanded.</summary>
    public void Reposition()
    {
        if (_hwnd == IntPtr.Zero || ActualWidth <= 0 || _dragging)
            return;
        var monitors = MonitorInfo.All();
        if (monitors.Count == 0)
            return;
        var placement = _settings.Current.Placement;
        var monitor = Placement.PickMonitor(placement.Monitor, monitors);
        var workDip = Placement.ToDip(monitor.WorkAreaPx, monitor.DpiScale);
        var collapsedDip = Panel.CollapsedHeightDip > 0 ? Panel.CollapsedHeightDip : ActualHeight;
        var rect = Placement.PlaceWidget(placement.Anchor, placement.OffsetX, placement.OffsetY,
            new Size(ActualWidth, ActualHeight), collapsedDip, _vm.ExpandUp, workDip);
        var px = Placement.ToPx(rect, monitor.DpiScale);
        MonitorInfo.MoveWindowPx(_hwnd, px.X, px.Y);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmWindowPosChanging && !_dragging && !_inPosChanging && _hwnd != IntPtr.Zero && lParam != IntPtr.Zero)
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((pos.flags & SwpNoSize) == 0 && pos.cx > 0 && pos.cy > 0)
            {
                _inPosChanging = true;
                try
                {
                    var monitors = MonitorInfo.All();
                    if (monitors.Count > 0)
                    {
                        var placement = _settings.Current.Placement;
                        var monitor = Placement.PickMonitor(placement.Monitor, monitors);
                        var workDip = Placement.ToDip(monitor.WorkAreaPx, monitor.DpiScale);
                        var sizeDip = new Size(pos.cx / monitor.DpiScale, pos.cy / monitor.DpiScale);
                        var collapsedDip = Panel.CollapsedHeightDip > 0 ? Panel.CollapsedHeightDip : sizeDip.Height;
                        var rectDip = Placement.PlaceWidget(placement.Anchor, placement.OffsetX, placement.OffsetY,
                            sizeDip, collapsedDip, _vm.ExpandUp, workDip);
                        var px = Placement.ToPx(rectDip, monitor.DpiScale);
                        pos.x = (int)Math.Round(px.X);
                        pos.y = (int)Math.Round(px.Y);
                        pos.flags &= ~SwpNoMove;
                        Marshal.StructureToPtr(pos, lParam, fDeleteOld: false);
                    }
                }
                finally
                {
                    _inPosChanging = false;
                }
            }
        }
        return IntPtr.Zero;
    }

    public event Action? Clicked;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var before = _hwnd == IntPtr.Zero ? Rect.Empty : MonitorInfo.WindowRectPx(_hwnd);
        _dragging = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        finally
        {
            _dragging = false;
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
        var collapsedDip = Panel.CollapsedHeightDip > 0 ? Panel.CollapsedHeightDip : windowDip.Height;
        var stripTop = _vm.HoveredProvider is not null && _vm.ExpandUp
            ? windowDip.Bottom - collapsedDip
            : windowDip.Top;
        var stripDip = new Rect(windowDip.X, stripTop, windowDip.Width, collapsedDip);
        var (anchor, x, y) = Placement.FromWindowRect(stripDip, workDip);
        var current = _settings.Current.Placement;
        var sameMonitor = current.Monitor == monitor.DeviceName || (current.Monitor is null && monitor.IsPrimary);
        if (sameMonitor && current.Anchor == anchor && current.OffsetX == x && current.OffsetY == y)
            return;
        Log.Info($"widget moved: monitor={monitor.DeviceName} anchor={anchor} offset={x},{y}");
        _settings.Update(s =>
        {
            s.Placement.Monitor = monitor.DeviceName;
            s.Placement.Anchor = anchor;
            s.Placement.OffsetX = x;
            s.Placement.OffsetY = y;
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }
}
