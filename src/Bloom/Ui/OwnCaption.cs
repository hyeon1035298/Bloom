using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Native;

namespace Bloom.Ui;

/// A normal window (taskbar, Alt+Tab, Windows' snapping) that draws its own caption instead of Windows' title bar.
/// DocWindow and the tool windows have one always (GlassFrame); the settings and AI chat windows have Windows' title
/// bar in the default style and their own in 이슬 (Put and Take switch it while the window is open).
internal static class OwnCaption
{
    /// How far in from the window's edge it can be sized.
    private const double ResizeBorder = 6;

    // DWM: the window's corners (round) and its one-pixel border (DWMWA_COLOR_DEFAULT: the system's)
    private const int CornerDefault = 0, CornerRound = 2;
    private const int BorderDefault = unchecked((int)0xFFFFFFFF);

    /// 이슬's caption on a window built with Windows' title bar: the title bar goes, the top `height` dips (at Bloom's
    /// scale 1) become the handle to drag it by, a double-click maximizes; what takes clicks there is marked
    /// WindowChrome.IsHitTestVisibleInChrome. Its corners round and its border takes 이슬's dark edge (`edge`).
    public static void Put(Window w, double height, Color edge)
    {
        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = height * Theme.Scale,
            GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(ResizeBorder),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        Dwm(w, CornerRound, edge.R | edge.G << 8 | edge.B << 16);
    }

    /// Windows' own title bar again, its corners and border the system's. A window that never had Put is left alone.
    /// The title bar is told whether the window is in front: WindowChrome's own handling of WM_NCACTIVATE leaves it
    /// drawn as in front otherwise, a window in the background showing a lit caption.
    public static void Take(Window w)
    {
        if (WindowChrome.GetWindowChrome(w) is null) return;
        WindowChrome.SetWindowChrome(w, null);
        Dwm(w, CornerDefault, BorderDefault);
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h != IntPtr.Zero) Win32.SendMessage(h, (uint)Win32.WM_NCACTIVATE, new IntPtr(w.IsActive ? 1 : 0), IntPtr.Zero);
    }

    private static void Dwm(Window w, int corner, int border)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        _ = Win32.DwmSetWindowAttribute(h, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        _ = Win32.DwmSetWindowAttribute(h, Win32.DWMWA_BORDER_COLOR, ref border, 4);
    }

    /// Maximized, Windows puts the window's edges (its resize border) past the screen's: how far, in dips, so the
    /// content can keep inside the work area. None while not maximized.
    public static Thickness Spill(Window w)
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
