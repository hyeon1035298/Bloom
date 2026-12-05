using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Bloom.Native;

namespace Bloom.Ui;

/// A window kept on its monitor: moved back inside the monitor's work area when it reaches past an edge (after it grew
/// with 크기), only as far as it has to, never resized. Nothing for a hidden, minimized or maximized window.
internal static class OnMonitor
{
    public static void Keep(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero || !w.IsVisible || w.WindowState != WindowState.Normal || !Win32.GetWindowRect(h, out var r)) return;
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return;
        var work = info.rcWork;
        // past the right or bottom edge back in; then the left and top edges win, for a window larger than the area
        int x = Math.Max(work.Left, Math.Min(r.Left, work.Right - (r.Right - r.Left)));
        int y = Math.Max(work.Top, Math.Min(r.Top, work.Bottom - (r.Bottom - r.Top)));
        if (x != r.Left || y != r.Top)
            Win32.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
