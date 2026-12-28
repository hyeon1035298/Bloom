using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// Whether a monitor's taskbar lies along its top, shown or auto-hidden: the notice cards' default place sits next to
/// it (NoticePlacement.TaskbarCenter) and 작업 카드's across from it. Shell_TrayWnd is the main monitor's taskbar, a
/// Shell_SecondaryTrayWnd each other one's. No taskbar counts as the bottom.
internal static partial class TaskbarEdge
{
    private const uint PrimaryMonitor = 1; // MONITORINFOF_PRIMARY

    /// A wide bar whose middle is above its monitor's (both px). Auto-hide moves the window mostly past the edge, which
    /// keeps its middle on the same side.
    public static bool Top(Win32.RECT bar, Win32.RECT monitor) =>
        bar.Right - bar.Left > bar.Bottom - bar.Top && bar.Top + bar.Bottom < monitor.Top + monitor.Bottom;

    public static bool AtTop(IntPtr monitor)
    {
        IntPtr bar = WindowOn(monitor, out var info);
        return bar != IntPtr.Zero && Win32.GetWindowRect(bar, out var r) && Top(r, info.rcMonitor);
    }

    /// The window of a monitor's taskbar; zero when it has none.
    public static IntPtr WindowOn(IntPtr monitor) => WindowOn(monitor, out _);

    private static IntPtr WindowOn(IntPtr monitor, out Win32.MONITORINFO info)
    {
        info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;
        return (info.dwFlags & PrimaryMonitor) != 0 ? Win32.FindWindow("Shell_TrayWnd", null) : Secondary(monitor);
    }

    /// The monitor a settings page shows (MonitorNames), by its middle; the main one when there is none.
    public static bool AtTop(MonitorNames.Screen? screen) => AtTop(Win32.MonitorFromPoint(
        screen is null ? default : new Win32.POINT { X = screen.X + (screen.Width / 2), Y = screen.Y + (screen.Height / 2) },
        screen is null ? Win32.MONITOR_DEFAULTTOPRIMARY : Win32.MONITOR_DEFAULTTONEAREST));

    private static IntPtr Secondary(IntPtr monitor)
    {
        for (IntPtr w = IntPtr.Zero; (w = Win32.FindWindowEx(IntPtr.Zero, w, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;)
            if (MonitorOf(w) == monitor) return w;
        return IntPtr.Zero;
    }

    /// Explorer keeps a taskbar's monitor on its window. Where the window is comes second: a hidden one lies mostly on the
    /// monitor past its edge, if there is one.
    private static IntPtr MonitorOf(IntPtr taskbar) =>
        GetProp(taskbar, "TaskbarMonitor") is var kept && kept != IntPtr.Zero ? kept : Win32.MonitorFromWindow(taskbar, Win32.MONITOR_DEFAULTTONEAREST);

    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr GetProp(IntPtr hwnd, string name);
}
