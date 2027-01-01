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
        if (IsShowing) SizeAcross(Settings.Current.Width);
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
