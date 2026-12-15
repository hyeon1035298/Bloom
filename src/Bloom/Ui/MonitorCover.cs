using System;
using System.Windows;
using System.Windows.Interop;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.Ui;

/// A window over one whole monitor (the Lens and capture overlays, the colour picker's, the recording backdrop): put on
/// the monitor and held there. Moved onto a monitor whose scale differs from the one it was made on, the window gets
/// WM_DPICHANGED, and WPF raises Window.DpiChanged and only then applies the message's suggested rectangle, the old size
/// times the scale ratio (HwndTarget.OnDpiChanged), so a fix made in DpiChanged is undone at once: on a 125 % monitor
/// beside a 100 % one the frozen screen showed 25 % larger, pushed right and down off the pixels the drag picks.
/// Every move and resize of the window, WPF's own included, goes through WM_WINDOWPOSCHANGING, where it is held to
/// the monitor instead.
internal static class MonitorCover
{
    /// From `w`'s SourceInitialized: `w` over `mon` (physical pixels), in the z-order `after` gives (HWND_TOPMOST,
    /// HWND_NOTOPMOST), and kept to it for as long as the window lives.
    public static void Cover(Window w, ScreenRect mon, IntPtr after)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        HwndSource.FromHwnd(h)?.AddHook((IntPtr _, int msg, IntPtr _, IntPtr lParam, ref bool _) =>
        {
            if (msg == Win32.WM_WINDOWPOSCHANGING) Hold(lParam, mon);
            return IntPtr.Zero;
        });
        Win32.SetWindowPos(h, after, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
    }

    /// A WM_WINDOWPOSCHANGING's move and resize made `mon`'s; a change of z-order, frame or showing passes as it is.
    internal static unsafe void Hold(IntPtr windowPos, ScreenRect mon)
    {
        var pos = (Win32.WINDOWPOS*)windowPos;
        if ((pos->flags & Win32.SWP_NOMOVE) == 0) (pos->x, pos->y) = (mon.X, mon.Y);
        if ((pos->flags & Win32.SWP_NOSIZE) == 0) (pos->cx, pos->cy) = (mon.Width, mon.Height);
    }
}
