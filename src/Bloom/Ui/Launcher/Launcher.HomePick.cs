using System;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// Restore a width saved with a previous home. Arranging the new one never widens the launcher.
internal sealed partial class Launcher
{
    private void TakeWidth(int was)
    {
        if (IsShowing && Handle != IntPtr.Zero && ScreenOf(OwnMonitor()) is var (work, scale))
        {
            // about its middle, kept inside the work area; one off every screen (QA's pictures) keeps its left edge
            Win32.GetWindowRect(Handle, out var r);
            int px = Math.Min((int)Math.Round(Settings.Current.Width * scale), work.Right - work.Left);
            bool onScreen = r.Right > work.Left && r.Left < work.Right && r.Bottom > work.Top && r.Top < work.Bottom;
            int x = onScreen ? Math.Clamp((r.Left + r.Right - px) / 2, work.Left, work.Right - px) : r.Left;
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, x, r.Top, px, r.Bottom - r.Top, Win32.SWP_NOACTIVATE);
            if (movedTo is not null) movedTo = new Win32.POINT { X = x, Y = r.Top };
        }
        host.Tools.LauncherSized((was, Settings.Current.Height), (Settings.Current.Width, Settings.Current.Height));
        host.Tools.Save();
    }

    /// The work area of `monitor` and its scale (pixels per dip, Bloom's zoom with it); null when it cannot be read.
    private static (Win32.RECT Work, double Scale)? ScreenOf(IntPtr monitor) =>
        OnMonitor.Area(monitor) is var (work, dpi) ? (work, dpi * Theme.Scale) : null;

    private IntPtr OwnMonitor() => Handle != IntPtr.Zero ? Win32.MonitorFromWindow(Handle, Win32.MONITOR_DEFAULTTONEAREST) : CursorMonitor();

    private static IntPtr CursorMonitor()
    {
        Win32.GetCursorPos(out var p);
        return Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
    }
}
