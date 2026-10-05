using System.Runtime.InteropServices;

namespace WidgetSpike;

public static class ClickThrough
{
    public const int WS_EX_TRANSPARENT = 0x20;
    public const int WS_EX_LAYERED = 0x80000;
    const int GWL_EXSTYLE = -20;

    public static int WithTransparent(int exStyle, bool on) =>
        (on ? exStyle | WS_EX_TRANSPARENT : exStyle & ~WS_EX_TRANSPARENT) | WS_EX_LAYERED;

    public static void Apply(IntPtr hwnd, bool on)
    {
        int current = Get(hwnd);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (IntPtr)WithTransparent(current, on));
    }

    public static int Get(IntPtr hwnd) => (int)GetWindowLongPtr(hwnd, GWL_EXSTYLE);

    public static bool CtrlDown() => (GetAsyncKeyState(0x11) & 0x8000) != 0;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
}
