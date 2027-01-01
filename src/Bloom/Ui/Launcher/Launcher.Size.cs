using System;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.Ui;

/// Sizing the launcher by its edges and corners: every view takes the room (the list's row grows, text and icons keep
/// their size) and the attached tools follow; on the home its upper and lower edge come to where a block ends
/// (Launcher.HomeSnap.cs). Let go, the size is kept (Settings.Width/Height, dip at 100 %: 설정 > 테마
/// > 글자와 창 크기 only multiplies it) for the next opening and the next start; 설정 > 테마 > 런처 창 크기 puts it back.
internal sealed partial class Launcher
{
    private bool sizing; // sized by hand: from the first WM_SIZING to WM_EXITSIZEMOVE (a drag by the handles is no sizing)
    private ScreenRect? placing;
    private bool moving, refitDue;
    private (int w, int h) sizedAt; // meanwhile, the size the attached tools were last laid out for
    private (int w, int h)? savedAt;

    // A tool can ask for a layout between two sizing messages, before the size is saved.
    internal (int w, int h) ToolLayoutSize => sizing ? savedAt ?? sizedAt : (Settings.Current.Width, Settings.Current.Height);

    // Old tool offsets could be measured against the visible edge instead of the saved launcher size.
    internal (int w, int h) ShownToolLayoutSize()
    {
        var size = ToolLayoutSize;
        if (ScreenOf(IsShowing ? OwnMonitor() : CursorMonitor()) is not var (work, k)) return size;
        var (width, height) = LauncherSize.Fit(size.w, size.h, k, work);
        return LauncherSize.Unscaled(width, height, k);
    }

    private void WireSizing()
    {
        SourceInitialized += (_, _) => HwndSource.FromHwnd(Handle)?.AddHook(SizeHook);
        SizeChanged += (_, _) =>
        {
            if (sizing) SizedByHand(false);
        };
    }

    private IntPtr SizeHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_WINDOWPOSCHANGING && placing is { } target && lParam != IntPtr.Zero)
            MonitorCover.Hold(lParam, target); // WPF's nested move for the new DPI must not scale the size twice
        if (msg == Win32.WM_ENTERSIZEMOVE) moving = true;
        if (msg == Win32.WM_EXITSIZEMOVE) moving = false;
        if (placing is null && LauncherSize.WorkChanged(msg, wParam.ToInt64()) && IsShowing && !Capturing)
        {
            if (!refitDue && !moving) Dispatcher.BeginInvoke(Refit, System.Windows.Threading.DispatcherPriority.Loaded);
            refitDue = true;
        }
        if (msg == Win32.WM_EXITSIZEMOVE && refitDue) Dispatcher.BeginInvoke(Refit, System.Windows.Threading.DispatcherPriority.Loaded);
        if (msg == Win32.WM_SIZING && !sizing)
        {
            sizing = true;
            sizedAt = HandSize(); // WM_SIZING comes before the window changes
            savedAt = (Settings.Current.Width, Settings.Current.Height);
            actions.Close(); // placed for the old size
            BeginEdge();
        }
        else if (msg == Win32.WM_EXITSIZEMOVE && sizing) SizedByHand(true);
        if (msg != Win32.WM_SIZING || !SnapEdge(wParam.ToInt32(), lParam)) return IntPtr.Zero;
        handled = true;
        return new IntPtr(1); // the rectangle Windows offered was changed
    }

    /// After Windows and WPF finish the move, on the open launcher's monitor, not the pointer's.
    private void Refit()
    {
        if (moving || !refitDue) return;
        refitDue = false;
        if (!IsShowing || WindowState != System.Windows.WindowState.Normal) return;
        PlaceOn(OwnMonitor(), true);
        host.Tools.Layout();
    }

    /// The physical pixels of a dip at 100 %: the screen's scale times Bloom's zoom.
    private double HandScale => ToolDock.Dpi(Handle) * Theme.Scale;

    /// The window's size now, as the settings keep it (dip at 100 %).
    private (int w, int h) HandSize()
    {
        Win32.GetWindowRect(Handle, out var r);
        return LauncherSize.Unscaled(r.Right - r.Left, r.Bottom - r.Top, HandScale);
    }

    /// While it is sized by hand, the attached tools follow; let go (`done`), the size is kept once, and a launcher
    /// dragged somewhere stays where its top-left corner went.
    private void SizedByHand(bool done)
    {
        var now = HandSize();
        var from = sizedAt;
        var saved = savedAt;
        savedAt = null;
        sizedAt = now;
        host.Tools.LauncherSized(from, now, saved);
        if (!done) return;
        sizing = false;
        (Settings.Current.Width, Settings.Current.Height) = now;
        Settings.Save();
        host.Tools.Save();
        if (movedTo is null) return;
        Win32.GetWindowRect(Handle, out var r);
        movedTo = new Win32.POINT { X = r.Left, Y = r.Top };
    }

    /// The least width by hand in `work` (dip at 100 %): what the open sidebar needs, where there is room for it.
    private static int LeastWidth(Win32.RECT work, double scale) =>
        Settings.Current.HomeSidebarHidden || !RailFitsIn(work, scale) ? LauncherSize.MinWidth : SidebarFrom;

    private static bool RailFitsIn(Win32.RECT work, double scale) => (work.Right - work.Left) / scale >= SidebarFrom;

    /// The window `width` wide (dip at 100 %, no less than it can be) about its middle, or from its left edge on, kept inside the work area;
    /// one off every screen (QA's pictures) keeps its left edge. From its left edge on, the place it was dragged to stays what it was.
    private void SizeAcross(int width, bool fromLeft = false)
    {
        if (Handle == IntPtr.Zero || ScreenOf(OwnMonitor()) is not var (work, scale) || !Win32.GetWindowRect(Handle, out var r)) return;
        int px = LauncherSize.Fit(Math.Max(width, LeastWidth(work, scale)), Settings.Current.Height, scale, work).width;
        bool onScreen = r.Right > work.Left && r.Left < work.Right && r.Bottom > work.Top && r.Top < work.Bottom;
        int x = r.Left;
        if (onScreen && fromLeft)
        {
            if (pushed is { } was && x == was.To) x = was.From; // the home's panel gets its room anew after this (KeepRoom)
            x = LauncherSize.Left(x, r.Right - r.Left, px, work, movedTo?.X);
        }
        else if (onScreen) x = Math.Clamp((r.Left + r.Right - px) / 2, work.Left, work.Right - px);
        PutAt(new ScreenRect(x, r.Top, px, r.Bottom - r.Top), work, scale);
        if (!fromLeft && movedTo is not null) movedTo = new Win32.POINT { X = x, Y = r.Top };
    }

    private void PutAt(ScreenRect place, Win32.RECT work, double scale, uint order = 0)
    {
        placing = place;
        try
        {
            HoldLeast(work, scale, raise: false);
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, place.X, place.Y, place.Width, place.Height, Win32.SWP_NOACTIVATE | order);
            HoldLeast(work, scale);
        }
        finally
        {
            placing = null;
        }
    }

    /// How small the window can be made by hand in `work`, and whether the sidebar has room there. Before the window is put in its place
    /// nothing is raised: a least size above the one it has would size it first.
    private void HoldLeast(Win32.RECT work, double scale, bool raise = true)
    {
        double dpi = scale / Theme.Scale;
        // A smaller remote desktop may not have room for the usual minimum. Restore it on a larger one.
        double wide = Math.Min(LeastWidth(work, scale) * Theme.Scale, Math.Floor((work.Right - work.Left) / dpi));
        double high = Math.Min(LauncherSize.MinHeight * Theme.Scale, Math.Floor((work.Bottom - work.Top) / dpi));
        (MinWidth, MinHeight) = raise ? (wide, high) : (Math.Min(MinWidth, wide), Math.Min(MinHeight, high));
        bool had = railFits;
        railFits = RailFitsIn(work, scale);
        if (railFits != had) SyncWorkspace();
    }

    /// 설정 > 테마 > 런처 창 크기: the default size again.
    public void ResetSize() => SetSize(Settings.DefaultWidth, Settings.DefaultHeight);

    /// A size as the settings keep it (dip at 100 %), at once while it shows.
    public void SetSize(int width, int height)
    {
        var was = (Settings.Current.Width, Settings.Current.Height);
        (Settings.Current.Width, Settings.Current.Height) = (width, height);
        Settings.Save();
        host.Tools.LauncherSized(was, (width, height));
        if (IsShowing)
        {
            PlaceOn(OwnMonitor(), true);
            host.Tools.Layout();
        }
        host.Tools.Save();
    }
}
