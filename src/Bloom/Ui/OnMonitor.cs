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
    /// A monitor's work area in pixels, with its own scale rather than the one of an old HWND.
    public static (Win32.RECT Work, double Dpi)? Area(IntPtr monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return null;
        if (Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || dpi == 0) dpi = 96;
        return (info.rcWork, dpi / 96.0);
    }

    /// The left and top edges win when the window is larger than the area.
    internal static (int x, int y) Within(Win32.RECT work, int x, int y, int width, int height) =>
        (Math.Max(work.Left, Math.Min(x, work.Right - width)), Math.Max(work.Top, Math.Min(y, work.Bottom - height)));

    /// The work area in the same units as a WPF window's size. Ask before a zoom can move the window's centre to another
    /// monitor. A window without a handle that opens in the middle of a screen has the one under the mouse, where it
    /// opens: it is centred for the size it then has. Null while the monitor isn't known.
    public static Size? Room(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero)
        {
            if (w.WindowStartupLocation != WindowStartupLocation.CenterScreen || !Win32.GetCursorPos(out var mouse)
                || Area(Win32.MonitorFromPoint(mouse, Win32.MONITOR_DEFAULTTONEAREST)) is not var (there, scale)) return null;
            return new Size(Math.Floor((there.Right - there.Left) / scale), Math.Floor((there.Bottom - there.Top) / scale));
        }
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return null;
        var work = info.rcWork;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
        return new Size(Math.Floor((work.Right - work.Left) / dpi.DpiScaleX), Math.Floor((work.Bottom - work.Top) / dpi.DpiScaleY));
    }

    /// How tall the work area is where a popup of `at` opens, or one at the mouse without it. Null while it isn't known.
    public static double? Tall(FrameworkElement? at)
    {
        IntPtr monitor;
        if (at is not null)
        {
            if (PresentationSource.FromVisual(at) is not HwndSource { Handle: var h }) return null;
            monitor = Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST);
        }
        else if (Win32.GetCursorPos(out var mouse)) monitor = Win32.MonitorFromPoint(mouse, Win32.MONITOR_DEFAULTTONEAREST);
        else return null;
        return Area(monitor) is var (work, scale) ? (work.Bottom - work.Top) / scale : null;
    }

    public static void Keep(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero || !w.IsVisible || w.WindowState != WindowState.Normal || !Win32.GetWindowRect(h, out var r)) return;
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return;
        var work = info.rcWork;
        var (x, y) = Within(work, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        if (x != r.Left || y != r.Top)
            Win32.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
