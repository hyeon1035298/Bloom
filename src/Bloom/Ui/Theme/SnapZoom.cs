using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// A snapped window reports Normal, but moving its live rectangle leaves the old restore size in Windows.
/// Replace that rectangle once. Positions are physical pixels; WPF minimums are DIPs.
internal readonly record struct SnapZoom(Win32.RECT Screen, Size Before, Size After)
{
    internal static SnapZoom? Plan(bool arranged, Win32.RECT restore, Win32.RECT work, double dpi,
        Size least, Size current, double from, double to)
    {
        if (!arranged) return null;
        var width = Theme.Zoomed((restore.Right - restore.Left) / dpi, least.Width, to / from, to, (work.Right - work.Left) / dpi);
        var height = Theme.Zoomed((restore.Bottom - restore.Top) / dpi, least.Height, to / from, to, (work.Bottom - work.Top) / dpi);
        int Pixels((double min, double size) span) => (int)Math.Max(Math.Ceiling(span.min * dpi), Math.Round(span.size * dpi));
        var fit = OnMonitor.Within(work, restore.Left, restore.Top, Pixels(width), Pixels(height));
        var box = new Win32.RECT { Left = fit.x, Top = fit.y, Right = fit.x + fit.width, Bottom = fit.y + fit.height };
        var before = new Size(Math.Min(current.Width, width.min), Math.Min(current.Height, height.min));
        return new SnapZoom(box, before, new Size(width.min, height.min));
    }

    internal static Win32.RECT Shift(Win32.RECT box, Win32.MONITORINFO display, bool toScreen)
    {
        int sign = toScreen ? 1 : -1;
        int dx = sign * (display.rcWork.Left - display.rcMonitor.Left);
        int dy = sign * (display.rcWork.Top - display.rcMonitor.Top);
        return new Win32.RECT { Left = box.Left + dx, Right = box.Right + dx, Top = box.Top + dy, Bottom = box.Bottom + dy };
    }

    /// A failed placement still consumes this change: writing Width instead would leave the old restore rectangle.
    public static bool Handled(Window window, Size least, double from, double to)
    {
        bool arranged = OnMonitor.Arranged(window);
        if (!arranged) return false;
        var hwnd = new WindowInteropHelper(window).Handle;
        var placement = new Win32.WINDOWPLACEMENT { length = Marshal.SizeOf<Win32.WINDOWPLACEMENT>() };
        var display = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        // Workspace coordinates use the window's monitor, even if its restore rectangle lies elsewhere.
        // Tool windows already use screen coordinates.
        bool tool = (Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TOOLWINDOW) != 0;
        if (Win32.GetWindowPlacement(hwnd, ref placement) &&
            (tool || Win32.GetMonitorInfo(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST), ref display)))
        {
            var normal = Shift(placement.rcNormalPosition, display, toScreen: true);
            var monitor = Win32.MonitorFromRect(ref normal, Win32.MONITOR_DEFAULTTONEAREST);
            var current = new Size(window.MinWidth, window.MinHeight);
            if (OnMonitor.Area(monitor) is { } area &&
                Plan(arranged, normal, area.Work, area.Dpi, least, current, from, to) is { } zoom &&
                zoom.Place(window, placement, display)) return true;
        }
        Log.Write("Could not update the snapped window placement.");
        return true;
    }

    internal bool Place(Window window, Win32.WINDOWPLACEMENT placement, Win32.MONITORINFO display)
    {
        var old = new Size(window.MinWidth, window.MinHeight);
        // Lower a shrinking minimum first. Raising it on a still-snapped window would resize it twice.
        (window.MinWidth, window.MinHeight) = (Before.Width, Before.Height);
        placement.showCmd = window.IsVisible ? Win32.SW_SHOWNOACTIVATE : Win32.SW_HIDE;
        placement.rcNormalPosition = Shift(Screen, display, toScreen: false);
        bool placed = Win32.SetWindowPlacement(new WindowInteropHelper(window).Handle, ref placement);
        var final = placed ? After : old;
        (window.MinWidth, window.MinHeight) = (final.Width, final.Height);
        return placed;
    }
}
