using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Bloom.Native;

/// The top-level windows a person sees on the screens, front to back, with the bounds they see them in.
internal static class SeenWindows
{
    /// The least width and height (physical pixels) of a window worth pointing at: helper windows of a few pixels and the
    /// strips some programs draw their shadow with are smaller.
    public const int Least = 24;

    /// Each window with its bounds and whether it is maximized. Left out: hidden, minimized and cloaked ones (another
    /// virtual desktop, a suspended Store app), ones the mouse goes through, wholly transparent ones, ones kept out of
    /// screenshots, tiny ones, and the desktop itself. Only reads what Windows keeps of each window, so a program that
    /// hangs doesn't hold it up.
    public static List<(IntPtr window, Win32.RECT box, bool maximized)> Now()
    {
        var seen = new List<(IntPtr, Win32.RECT, bool)>();
        var name = new StringBuilder(16); // the desktop's class names fit, and a longer one is none of them
        Win32.EnumWindows((h, _) =>
        {
            if (Win32.IsWindowVisible(h) && !Win32.IsIconic(h) && !Through(h) && !Win32.Cloaked(h) && Box(h) is { } box
                && box.Right - box.Left >= Least && box.Bottom - box.Top >= Least && !Desktop(h, name) && !Win32.HiddenFromCapture(h))
                seen.Add((h, box, (Win32.GetWindowLongPtr(h, GWL_STYLE).ToInt64() & WS_MAXIMIZE) != 0));
            return true;
        }, IntPtr.Zero);
        return seen;
    }

    /// The mouse goes through it, or nothing of it shows.
    private static bool Through(IntPtr h)
    {
        long ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64();
        if ((ex & Win32.WS_EX_TRANSPARENT) != 0) return true;
        return (ex & Win32.WS_EX_LAYERED) != 0 && GetLayeredWindowAttributes(h, out _, out byte alpha, out uint set) && (set & LWA_ALPHA) != 0 && alpha == 0;
    }

    /// The window's bounds as they are seen. One cut to a shape (a bar in the middle of a window as large as the screen) is
    /// as large as its shape; null when the shape is empty.
    private static Win32.RECT? Box(IntPtr h)
    {
        if (!Win32.GetWindowRect(h, out var whole)) return null;
        var box = Win32.SeenBounds(h) ?? whole;
        int kind = Win32.GetWindowRgnBox(h, out var shape);
        if (kind == EmptyShape) return null;
        if (kind > EmptyShape)
        {
            box.Left = Math.Max(box.Left, whole.Left + shape.Left);
            box.Top = Math.Max(box.Top, whole.Top + shape.Top);
            box.Right = Math.Min(box.Right, whole.Left + shape.Right);
            box.Bottom = Math.Min(box.Bottom, whole.Top + shape.Bottom);
        }
        return box;
    }

    private static bool Desktop(IntPtr h, StringBuilder name)
    {
        name.Clear();
        _ = Win32.GetClassName(h, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW";
    }

    private const int GWL_STYLE = -16, EmptyShape = 1;
    private const long WS_MAXIMIZE = 0x01000000;
    private const uint LWA_ALPHA = 2;

    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint key, out byte alpha, out uint flags);
}
