using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Bloom.Addons;
using Bloom.Native;

namespace Bloom.Ui;

/// What the notices keep clear of at the primary monitor's edge, in DIPs: the island window (a pill a taskbar add-on
/// keeps at the middle of the taskbar's edge, top or bottom, drawn in explorer; its window also spans the taskbar pill
/// it turns into, so what shows is the window's region, read here as the region's box moved to the window) and the
/// taskbar while it shows. Where Pill taskbar runs as a program of its own, its pill and islands are what is looked at
/// (OwnTaskbar), on whichever edge they are.
internal static class NoticeIsland
{
    private const string ClassPrefix = "PillTaskbarIsland_";

    /// QA: this box (DIP) in place of a look at the screen (and no taskbar).
    public static Rect? Fake;

    private static IntPtr island; // the island window the last search found
    private static TaskbarWindows.Found own = TaskbarWindows.Found.None; // what the last look for Pill taskbar's own program found
    private static IntPtr ownMonitor; // ... for this monitor
    private static long ownAt; // ... at this tick (ms)
    private const long OwnKept = 1000; // as long as the notices' own look lasts

    /// The island alone, looked for through the windows. One along a side is none: it is drawn at the top or the bottom.
    public static Rect? Find() => Look(true).Island;

    /// The island on `monitor` in physical pixels, for windows placed by monitor pixels: the capture's overlays keep
    /// their hint and bar off it. The add-on keeps an island on every monitor's taskbar, not only the primary one.
    public static Rect? FindPixels(IntPtr monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return null;
        if (Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || dpi == 0) dpi = 96;
        double s = dpi / 96.0;
        Rect? box;
        if (Fake is { } fake)
            box = info.rcMonitor.Left == 0 && info.rcMonitor.Top == 0 ? fake : null; // the QA box is on the primary monitor
        else if (OwnTaskbar.IslandOn(TaskbarWindows.Find(monitor), info.rcMonitor, s) is var shown && shown != IntPtr.Zero)
            box = Win32.GetWindowRect(shown, out var at) ? OwnTaskbar.Box(at, info.rcMonitor, s) : null;
        else
        {
            IntPtr h = Search(info.rcMonitor);
            box = h != IntPtr.Zero && Win32.GetWindowRect(h, out var window)
                ? NoticePlacement.Island(window, Win32.GetWindowRgnBox(h, out var region), region, info.rcMonitor, s)
                : null;
        }
        return box is { } r ? new Rect(r.X * s, r.Y * s, r.Width * s, r.Height * s) : null;
    }

    /// The island window on `monitor`, zero when there is none (or in QA). Its window spans the taskbar pill the island
    /// opens into; that of Pill taskbar's own program is the island alone.
    public static IntPtr WindowOn(IntPtr monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (Fake is not null || !Win32.GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;
        IntPtr shown = OwnTaskbar.IslandOn(TaskbarWindows.Find(monitor), info.rcMonitor, ScaleOf(monitor));
        return shown != IntPtr.Zero ? shown : Search(info.rcMonitor);
    }

    /// The island and the taskbar as they show now. `search`: look through the windows for the island (once a second);
    /// else the window found last is read again (every frame while the taskbar moves).
    public static Above Look(bool search)
    {
        if (Fake is { } fake) return new Above(fake, null);
        IntPtr primary = Primary;
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(primary, ref info)) return default;
        double scale = ScaleOf(primary);
        var shown = OwnTaskbar.Shown(Own(search), info.rcMonitor, scale);
        if (shown != default) return shown with { Taskbar = shown.Taskbar ?? Bar(info.rcMonitor, scale) };
        if (search || !Win32.IsWindow(island)) island = Search(info.rcMonitor);
        Rect? box = null;
        if (island != IntPtr.Zero && Win32.IsWindowVisible(island) && Win32.GetWindowRect(island, out var window))
            box = NoticePlacement.Island(window, Win32.GetWindowRgnBox(island, out var region), region, info.rcMonitor, scale);
        return new Above(box, Bar(info.rcMonitor, scale));
    }

    /// The primary monitor's taskbar window (zero when there is none): Pill taskbar's own pill, else Windows'.
    public static IntPtr TaskbarWindow => Own(false).Pill is var pill && pill != IntPtr.Zero ? pill : TaskbarWindows.WindowsBar();

    /// Whether the main monitor's taskbar lies along its top (NoticePlacement.TaskbarCenter); in QA, the bottom.
    public static bool TaskbarAtTop()
    {
        if (Fake is not null) return false;
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        bool? top = Own(false).Pill is var pill && pill != IntPtr.Zero && Win32.GetMonitorInfo(Primary, ref info)
            ? OwnTaskbar.AtTop(pill, info.rcMonitor, ScaleOf(Primary)) : null;
        return top ?? TaskbarEdge.AtTop((MonitorNames.Screen?)null);
    }

    private static IntPtr Primary => Win32.MonitorFromPoint(new Win32.POINT { X = 0, Y = 0 }, Win32.MONITOR_DEFAULTTOPRIMARY);

    private static double ScaleOf(IntPtr monitor) =>
        Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi != 0 ? dpi / 96.0 : 1;

    /// Pill taskbar's own windows for the primary monitor. Between two searches the ones found last are kept, as this is
    /// asked at every frame; what they show is read anew each time. UI thread.
    private static TaskbarWindows.Found Own(bool search)
    {
        IntPtr primary = Primary;
        long now = Environment.TickCount64;
        if (!search && primary == ownMonitor && now - ownAt < OwnKept && (own.Pill == IntPtr.Zero || Win32.IsWindow(own.Pill))) return own;
        (ownMonitor, ownAt) = (primary, now);
        return own = TaskbarWindows.Find(primary);
    }

    private static Rect? Bar(Win32.RECT monitor, double scale)
    {
        IntPtr h = TaskbarWindows.WindowsBar();
        if (h == IntPtr.Zero || !Win32.IsWindowVisible(h) || !Win32.GetWindowRect(h, out var window)) return null;
        return NoticePlacement.Taskbar(window, Win32.GetWindowRgnBox(h, out var region), region, monitor, scale);
    }

    /// The island window on this monitor: one a monitor, so the first visible one whose window is on it (its region
    /// may be empty for now, while the taskbar shows).
    private static IntPtr Search(Win32.RECT monitor)
    {
        IntPtr found = IntPtr.Zero;
        var name = new StringBuilder(64);
        Win32.EnumWindows((h, _) =>
        {
            name.Clear();
            if (Win32.GetClassName(h, name, name.Capacity) <= 0 || !name.ToString().StartsWith(ClassPrefix, StringComparison.Ordinal) || !Win32.IsWindowVisible(h)) return true;
            if (!Win32.GetWindowRect(h, out var w) || w.Right <= monitor.Left || w.Left >= monitor.Right || w.Bottom <= monitor.Top || w.Top >= monitor.Bottom) return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}

/// What shows above the cards: the island's box and the taskbar's, each null while it doesn't show, and those of the
/// islands in the corners where they are windows of their own (OwnTaskbar).
internal readonly record struct Above(Rect? Island, Rect? Taskbar, Rect? Corner = null, Rect? OtherCorner = null)
{
    public IEnumerable<Rect> Boxes
    {
        get
        {
            if (Island is { } i) yield return i;
            if (Taskbar is { } t) yield return t;
            if (Corner is { } c) yield return c;
            if (OtherCorner is { } o) yield return o;
        }
    }
}
