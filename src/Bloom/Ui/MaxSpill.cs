using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// Maximized, Windows puts a window drawn to its edges (WindowChrome) past its monitor's work area by its resize
/// border: how far on each side, in dip, so the content can keep inside. None when it is not maximized.
internal static class MaxSpill
{
    public static Thickness Of(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (w.WindowState != WindowState.Maximized || h == IntPtr.Zero || !Win32.GetWindowRect(h, out var r)) return new Thickness();
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return new Thickness();
        var dpi = VisualTreeHelper.GetDpi(w);
        var work = info.rcWork;
        return new Thickness(Math.Max(0, work.Left - r.Left) / dpi.DpiScaleX, Math.Max(0, work.Top - r.Top) / dpi.DpiScaleY,
            Math.Max(0, r.Right - work.Right) / dpi.DpiScaleX, Math.Max(0, r.Bottom - work.Bottom) / dpi.DpiScaleY);
    }
}
