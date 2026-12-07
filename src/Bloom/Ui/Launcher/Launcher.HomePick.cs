using System;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// 홈 편집's columns picker (HomeViews.ColumnPicker, over the blocks): 1 · 2 · 3 kept as Settings.HomeColumnCount. A
/// launcher too narrow for the count picked (each column ColumnMin wide, after Bloom's zoom) is widened to fit, within its
/// monitor's work area (as wide as fits there), and keeps that width as a resize by hand would. A launcher narrowed by
/// hand later shows as many columns as fit (HomeColumns.Fit); the pick stays and comes back once it is wide again.
internal sealed partial class Launcher
{
    /// The launcher built last (the app has one; QA and tests may build more): SetHomeColumns widens it.
    private static Launcher? current;

    /// The tutorial's (or anyone's) way to pick the home's columns: kept, and the launcher widened to fit them whether
    /// it shows or not (its next opening has the width).
    public static void SetHomeColumns(int count)
    {
        if (current is { } w)
        {
            w.PickColumns(count);
            return;
        }
        // no launcher yet: the width it will open with, the list as wide as the window (as it is in both styles)
        count = Math.Clamp(count, 1, Home.MaxColumns);
        Settings.Current.HomeColumnCount = count;
        if (WidthFor(count, 0, CursorMonitor()) is { } fit && fit.Width > Settings.Current.Width)
            Settings.Current.Width = Math.Max(fit.Width, LauncherSize.MinWidth);
        Settings.Save();
    }

    /// The columns the home shows at the list's width now (before the first layout: at the window's).
    private int HomeLaidOut() => HomeColumns.Fit(body.ActualWidth > 0 ? body.ActualWidth : Width / Theme.Scale, Home.Picked());

    /// The cuts kept for `count` columns: two columns' share as it has always been kept, three's on their own.
    private static double[] KeptCuts(int count) =>
        HomeColumns.Sane(count == 2 ? [Settings.Current.HomeSplit] : Settings.Current.HomeSplit3, count);

    /// The picker over the blocks while 홈 편집 is on.
    private FrameworkElement ColumnPicker() => HomeViews.ColumnPicker(Home.Picked(), HomeLaidOut(), Home.MaxColumns, PickColumns);

    /// A count pressed in the picker: kept, the launcher widened to fit it, the home drawn again.
    public void PickColumns(int count)
    {
        count = Math.Clamp(count, 1, Home.MaxColumns);
        Settings.Current.HomeColumnCount = count;
        Settings.Save();
        WidenFor(count);
        if (IsVisible && Mode == Mode.Root && box.Text.Length == 0) Refresh(true);
    }

    /// The launcher as wide as `count` columns of ColumnMin need, if it is narrower, as far as its monitor's work area
    /// allows; the width kept (Settings.Width) as a resize by hand keeps it, the attached tools told.
    private void WidenFor(int count)
    {
        double list = homeGrid.ActualWidth > 0 ? homeGrid.ActualWidth : body.ActualWidth > 0 ? body.ActualWidth : Width / Theme.Scale;
        double need = count * HomeColumns.ColumnMin;
        if (list >= need) return;
        double window = (ActualWidth > 0 ? ActualWidth : Width) / Theme.Scale; // dip at 100 %, as the settings keep it
        double chrome = Math.Max(0, window - list); // the frame and margins around the list
        var mon = Handle != IntPtr.Zero ? Win32.MonitorFromWindow(Handle, Win32.MONITOR_DEFAULTTONEAREST) : CursorMonitor();
        if (WidthFor(count, chrome, mon) is not { } fit) return;
        var (width, work, scale) = fit;
        var was = (Settings.Current.Width, Settings.Current.Height);
        if (width <= was.Width && width <= window) return;
        Settings.Current.Width = Math.Max(width, LauncherSize.MinWidth);
        Settings.Save();
        if (IsVisible && Handle != IntPtr.Zero)
        {
            // wider about its middle, kept inside the work area; one off every screen (QA's pictures) only grows where it is
            Win32.GetWindowRect(Handle, out var r);
            int px = Math.Min((int)Math.Round(Settings.Current.Width * scale), work.Right - work.Left);
            bool onScreen = r.Right > work.Left && r.Left < work.Right && r.Bottom > work.Top && r.Top < work.Bottom;
            int x = onScreen ? Math.Clamp((r.Left + r.Right - px) / 2, work.Left, work.Right - px) : r.Left;
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, x, r.Top, px, r.Bottom - r.Top, Win32.SWP_NOACTIVATE);
            if (movedTo is not null) movedTo = new Win32.POINT { X = x, Y = r.Top };
        }
        host.Tools.LauncherSized(was, (Settings.Current.Width, Settings.Current.Height));
        host.Tools.Save();
    }

    /// The launcher's width (dip at 100 %, as Settings.Width keeps it) for `count` columns of ColumnMin with `chrome`
    /// around the list, as far as the work area of `monitor` allows; with that work area and its scale (pixels per dip).
    /// Null when the monitor cannot be read.
    private static (int Width, Win32.RECT Work, double Scale)? WidthFor(int count, double chrome, IntPtr monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return null;
        if (Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || dpi == 0) dpi = 96;
        double scale = dpi / 96.0 * Theme.Scale;
        var work = info.rcWork;
        int most = (int)Math.Floor((work.Right - work.Left) / scale);
        // one more: rounding to pixels takes none from a column
        return (Math.Min((int)Math.Ceiling(count * HomeColumns.ColumnMin + chrome) + 1, most), work, scale);
    }

    private static IntPtr CursorMonitor()
    {
        Win32.GetCursorPos(out var p);
        return Win32.MonitorFromPoint(p, Win32.MONITOR_DEFAULTTONEAREST);
    }
}
