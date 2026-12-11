using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace UsageCounter.App.Services;

/// <summary>
/// Click-through via <c>WS_EX_TRANSPARENT</c>; holding Ctrl makes the widget interactive.
/// Ctrl is polled with <c>GetAsyncKeyState</c> every 40 ms (no global keyboard hook, spec §4.1).
/// </summary>
public sealed class ClickThrough
{
    public const int WS_EX_TRANSPARENT = 0x20;
    public const int WS_EX_LAYERED = 0x80000;
    private const int GWL_EXSTYLE = -20;

    private readonly IntPtr _hwnd;
    private readonly DispatcherTimer _timer;
    private bool? _applied;

    public ClickThrough(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) => Poll();
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Poll();
            _timer.Start();
            return;
        }
        _timer.Stop();
        ApplyIfChanged(false);
    }

    private void Poll() => ApplyIfChanged(!CtrlDown());

    private void ApplyIfChanged(bool transparent)
    {
        if (_applied == transparent)
            return;
        _applied = transparent;
        Apply(_hwnd, transparent);
    }

    public static int WithTransparent(int exStyle, bool on) =>
        (on ? exStyle | WS_EX_TRANSPARENT : exStyle & ~WS_EX_TRANSPARENT) | WS_EX_LAYERED;

    public static void Apply(IntPtr hwnd, bool on)
    {
        var current = (int)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, WithTransparent(current, on));
    }

    public static bool CtrlDown() => (GetAsyncKeyState(0x11) & 0x8000) != 0;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
}
