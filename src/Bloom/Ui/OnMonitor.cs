using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Bloom.Native;

namespace Bloom.Ui;

/// Place a window on a work area without undoing a deliberate move across monitors.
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

    internal static (int x, int y, int width, int height) Within(Win32.RECT work, int x, int y, int width, int height)
    {
        width = Math.Min(width, work.Right - work.Left);
        height = Math.Min(height, work.Bottom - work.Top);
        return (Math.Clamp(x, work.Left, work.Right - width), Math.Clamp(y, work.Top, work.Bottom - height), width, height);
    }

    internal static bool Offstage(double left) => Unattended.On && left <= -30000;

    /// Older maximized windows could pair the work area's size with the old normal window's offset.
    public static void Place(Window window, double[]? saved, bool maximized)
    {
        if (saved is not { Length: 4 } b || !Array.TrueForAll(b, double.IsFinite) || b[2] <= 0 || b[3] <= 0) return;
        var (box, minimum) = Restored(new Rect(b[0], b[1], b[2], b[3]), maximized, new Size(window.Width, window.Height),
            Areas(pixels: false), new Size(window.MinWidth, window.MinHeight));
        if (box.IsEmpty) return;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        (window.MinWidth, window.MinHeight) = (minimum.Width, minimum.Height);
        (window.Left, window.Top, window.Width, window.Height) = (box.X, box.Y, box.Width, box.Height);
    }

    internal static (Rect Box, Size Minimum) Restored(Rect box, bool maximized, Size normal, IEnumerable<Rect> areas, Size minimum = default)
    {
        // The initial minimum came from the monitor under the pointer, not necessarily the saved one.
        var initial = new Rect(box.X, box.Y, Math.Max(minimum.Width, box.Width), Math.Max(minimum.Height, box.Height));
        var (title, close) = Caption(initial, areas);
        if (title is not { } area) return (Rect.Empty, minimum);
        minimum = new Size(Math.Min(minimum.Width, area.Width), Math.Min(minimum.Height, area.Height));
        bool offset = Fills(box, area);
        if (maximized && offset)
        {
            // The old size is not a normal size, but its title still identifies the right screen.
            var centre = new Point(area.Left + (area.Width - normal.Width) / 2, area.Top + (area.Height - normal.Height) / 2);
            return (Within(area, new Rect(centre, normal)), minimum);
        }
        if (offset || !close || box.Width <= area.Width && initial.Width > area.Width)
            return (Within(area, initial), minimum);
        // The title and close button can span two monitors, but the input must fit below them.
        if (initial.Height > area.Height) initial = new Rect(initial.X, area.Top, initial.Width, area.Height);
        return (initial, minimum);
    }

    internal static bool Fills(Rect box, Rect area) =>
        Math.Abs(box.Width - area.Width) <= 0.5 && Math.Abs(box.Height - area.Height) <= 0.5 &&
        box.Right > area.Right + 0.5 && box.Bottom > area.Bottom + 0.5;

    internal static Rect Within(Rect area, Rect box)
    {
        box.Width = Math.Min(box.Width, area.Width);
        box.Height = Math.Min(box.Height, area.Height);
        box.X = Fit(box.X, area.Left, area.Right, box.Width);
        box.Y = Fit(box.Y, area.Top, area.Bottom, box.Height);
        return box;
    }

    // With a fractional monitor origin, subtracting a full span can round just below the start.
    internal static double Fit(double value, double start, double end, double length = 0) =>
        Math.Clamp(value, start, Math.Max(start, end - length));

    [DllImport("user32.dll")] private static extern bool IsWindowArranged(IntPtr hwnd);

    // WPF reports a snapped window as Normal, although Windows still owns its bounds.
    internal static bool Arranged(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        return h != IntPtr.Zero && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362) && IsWindowArranged(h);
    }

    internal static bool Title(Rect box, Rect area, double dpi = 1)
    {
        var part = Rect.Intersect(box, area);
        return !part.IsEmpty && part.Top - box.Top < 24 * dpi && part.Width >= 120 * dpi && part.Height >= Math.Min(box.Height, 120 * dpi);
    }

    // Saved bounds are in DIPs. A live HWND uses pixels even when it straddles screens of different scales.
    private static IEnumerable<Rect> Areas(bool pixels)
    {
        foreach (var monitor in Launcher.Monitors())
        {
            if (Area(monitor) is not { } info) continue;
            var work = info.Work;
            double k = pixels ? 1 : info.Dpi;
            yield return new Rect(work.Left / k, work.Top / k, (work.Right - work.Left) / k, (work.Bottom - work.Top) / k);
        }
    }

    private static (Rect? title, bool close) Caption(Rect box, IEnumerable<Rect> areas, double unit = 1)
    {
        var button = new Point(box.Right - 18 * unit, box.Top + 18 * unit);
        Rect? title = null;
        bool close = false;
        foreach (var area in areas)
        {
            if (Title(box, area, unit)) title ??= area;
            close |= area.Contains(button);
            if (title is not null && close) break;
        }
        return (title, close);
    }

    /// WPF updates the normal bounds during a restore or DPI change. Let a manual
    /// move or resize finish wherever the owner left it, including across monitors.
    public static void Follow(Window w)
    {
        bool moving = false;
        System.Windows.Threading.DispatcherOperation? pending = null;
        void Schedule()
        {
            if (pending is not null || moving || !w.IsVisible || w.WindowState != WindowState.Normal) return;
            pending = w.Dispatcher.BeginInvoke(() =>
            {
                pending = null;
                if (!moving) Keep(w, onlyIfUnreachable: true);
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        w.StateChanged += (_, _) => Schedule();
        w.IsVisibleChanged += (_, _) => Schedule();
        w.SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(w).Handle)?.AddHook(
            (IntPtr hwnd, int message, IntPtr what, IntPtr data, ref bool handled) =>
            {
                if (message == Win32.WM_ENTERSIZEMOVE)
                {
                    moving = true;
                    pending?.Abort();
                    pending = null;
                }
                if (message == Win32.WM_EXITSIZEMOVE) moving = false;
                if (LauncherSize.WorkChanged(message, what.ToInt64())) Schedule();
                return IntPtr.Zero;
            });
    }

    /// The work area in the same units as a WPF window's size. Ask before a zoom can move the window's centre to another
    /// monitor. A window without a handle that opens in the middle of a screen has the one under the mouse, where it
    /// opens: it is centred for the size it then has. Null while the monitor isn't known.
    public static Size? Room(Window w) => Work(w)?.Size;

    internal static Rect? Work(Window w)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero)
        {
            if (w.WindowStartupLocation != WindowStartupLocation.CenterScreen || !Win32.GetCursorPos(out var mouse)
                || Area(Win32.MonitorFromPoint(mouse, Win32.MONITOR_DEFAULTTONEAREST)) is not var (there, scale)) return null;
            return new Rect(there.Left / scale, there.Top / scale, Math.Floor((there.Right - there.Left) / scale), Math.Floor((there.Bottom - there.Top) / scale));
        }
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return null;
        var work = info.rcWork;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
        return new Rect(work.Left / dpi.DpiScaleX, work.Top / dpi.DpiScaleY, Math.Floor((work.Right - work.Left) / dpi.DpiScaleX), Math.Floor((work.Bottom - work.Top) / dpi.DpiScaleY));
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

    public static void Keep(Window w, bool onlyIfUnreachable = false)
    {
        IntPtr h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero || !w.IsVisible || w.WindowState != WindowState.Normal || !Win32.GetWindowRect(h, out var r)) return;
        if (Offstage(r.Left)) return;
        if (onlyIfUnreachable)
        {
            var box = new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            if (Caption(box, Areas(pixels: true), System.Windows.Media.VisualTreeHelper.GetDpi(w).DpiScaleX) is (not null, true)) return;
        }
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info)) return;
        var work = info.rcWork;
        var (x, y, width, height) = Within(work, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        if (x != r.Left || y != r.Top || width != r.Right - r.Left || height != r.Bottom - r.Top)
            Win32.SetWindowPos(h, IntPtr.Zero, x, y, width, height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
