using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Native;

namespace Bloom.Ui;

/// A window that wears Windows' own title bar in the default style (설정, AI 채팅) in 이슬: drawn to its edges
/// (WindowChrome), its surface 이슬's glass (DewGlass, one piece), maximized square and kept inside the work area.
/// Its top band (the caption the window asks for) is the handle to drag, snap and double-click it by wherever nothing
/// there takes the mouse (a control, a field, anything with a hand or text cursor, or what is marked hit-test visible
/// in the chrome, as the window buttons are). Switching styles while it is open puts the title bar back or takes it
/// away. The window's surfaces are its own to paint (DewWindowChrome), by what Fill says the glass leaves to it.
internal sealed class DewWindowShape
{

    /// The edges that size the window (dip), as the launcher's and the document windows'.
    private const double ResizeBorder = 6;

    private readonly Window w;
    private readonly Panel root;
    private readonly double band; // the band along the top that drags the window (dip, at Bloom's 크기 1)
    private bool on;
    private HwndSourceHook? hook;
    private Color? targetWas; // the window's composition background before 이슬, put back on leaving
    private bool sysMenuWas; // whether the window had a system menu before 이슬 took it away

    public DewWindowShape(Window w, Panel root, double band)
    {
        this.w = w;
        this.root = root;
        this.band = band;
        w.StateChanged += (_, _) => Fit();
        w.LocationChanged += (_, _) => Fit();
    }

    private IntPtr Handle => new WindowInteropHelper(w).Handle;

    /// What the window paints under its content itself in 이슬: nothing where the glass shows, its own solid ground on a
    /// QA picture or a broken glass. Solid until Apply has run in 이슬 on a window with a handle.
    public DewFill Fill { get; private set; } = DewFill.Solid;

    /// The window in the style and theme now (its SourceInitialized and every Theme.Changed). The default style only
    /// colours the title bar (Shots.SolidCaption).
    public void Apply()
    {
        IntPtr hwnd = Handle;
        if (!UiStyle.Dew)
        {
            if (on) Leave(hwnd);
            Fill = DewFill.Solid;
            Shots.SolidCaption(w);
            return;
        }
        if (hwnd == IntPtr.Zero) return;
        if (!on) Enter(hwnd);
        // QA pictures (an off-screen window, WPF's drawing only) and a broken glass: the window draws its own surface
        bool offscreen = w.Left <= -30000;
        Fill = offscreen ? DewFill.Solid : DewGlass.Apply(w, Theme.P.Dark, Theme.Acrylic, (x, y, zoomed) => DewGlass.Whole(hwnd, x, y, zoomed));
        Fit();
    }

    private void Enter(IntPtr hwnd)
    {
        on = true;
        ClearTypeBack.Forget(w);
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) targetWas = target.BackgroundColor;
        WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(ResizeBorder), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        // no system menu: over the glass DWM would paint its own caption buttons (DocWindow); the minimize and maximize
        // boxes and the sizing frame stay, which Windows' snapping goes by
        long style = Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        sysMenuWas = (style & WS_SYSMENU) != 0;
        SetStyle(hwnd, style & ~WS_SYSMENU);
        hook = DragHook;
        HwndSource.FromHwnd(hwnd)?.AddHook(hook); // after WindowChrome's: asked first
    }

    private void Leave(IntPtr hwnd)
    {
        on = false;
        if (hook is not null) HwndSource.FromHwnd(hwnd)?.RemoveHook(hook);
        hook = null;
        DewGlass.Leave(hwnd);
        WindowChrome.SetWindowChrome(w, null);
        // only the system menu comes back: the rest of the style is the window's now (shown, maximized, minimized), not
        // what it was on entering (a window entering at SourceInitialized was not shown yet)
        long now = Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        SetStyle(hwnd, sysMenuWas ? now | WS_SYSMENU : now);
        // the title bar's icon given again: a window first shown in 이슬, with no system menu, has an inactive caption
        // without it otherwise until its icon changes (giving it the same icon again is not a change)
        IntPtr icon = Win32.SendMessage(hwnd, WM_GETICON, new IntPtr(ICON_SMALL), IntPtr.Zero);
        Win32.SendMessage(hwnd, WM_SETICON, new IntPtr(ICON_SMALL), IntPtr.Zero);
        Win32.SendMessage(hwnd, WM_SETICON, new IntPtr(ICON_SMALL), icon);
        // DWM as it draws a window it was never asked about
        int def = 0, colour = DWMWA_COLOR_DEFAULT;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref def, 4);
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, ref def, 4);
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref def, 4);
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_BORDER_COLOR, ref colour, 4);
        var none = new Win32.MARGINS();
        _ = Win32.DwmExtendFrameIntoClientArea(hwnd, ref none);
        if (targetWas is { } was && HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) target.BackgroundColor = was;
        root.Margin = new Thickness();
        // the title bar told whether the window is in front: WindowChrome's own handling of WM_NCACTIVATE leaves it
        // drawn as in front otherwise, a window in the background showing a lit caption
        Win32.SendMessage(hwnd, (uint)Win32.WM_NCACTIVATE, new IntPtr(w.IsActive ? 1 : 0), IntPtr.Zero);
        // WPF's surface as a window opened opaque has it; ClearType asked of every element where it can't be made anew
        if (!FreshSurface.Renew(w)) ClearTypeBack.Restore(w);
    }

    private static void SetStyle(IntPtr hwnd, long style)
    {
        Win32.SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));
        Win32.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED);
    }

    /// Maximized, the content keeps inside the work area (the window reaches past it by its resize border).
    private void Fit()
    {
        if (!on) return;
        var spill = MaxSpill.Of(w);
        if (root.Margin != spill) root.Margin = spill;
    }

    /// The top band answers Windows' hit test as the caption where nothing under the pointer takes the mouse.
    private IntPtr DragHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_NCHITTEST || !on || !OnBand(lParam)) return IntPtr.Zero;
        handled = true;
        return new IntPtr(HTCAPTION);
    }

    private bool OnBand(IntPtr lParam)
    {
        long lp = lParam.ToInt64();
        var screen = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
        try
        {
            var inWindow = w.PointFromScreen(screen);
            bool edge = inWindow.X < ResizeBorder || inWindow.Y < ResizeBorder || inWindow.X > w.ActualWidth - ResizeBorder;
            if (w.WindowState != WindowState.Maximized && edge) return false; // WindowChrome's sizing edges
            var p = root.PointFromScreen(screen);
            return p.Y >= 0 && p.Y <= band && !TakesMouse(root.InputHitTest(p) as DependencyObject);
        }
        catch (InvalidOperationException)
        {
            return false; // not on screen (closing)
        }
    }

    /// `d` or what holds it (up to the root) takes the mouse itself.
    private bool TakesMouse(DependencyObject? d)
    {
        for (; d is not null && !ReferenceEquals(d, root); d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is ButtonBase or TextBoxBase or ScrollBar or Thumb or Selector) return true;
            if (d is UIElement ui && WindowChrome.GetIsHitTestVisibleInChrome(ui)) return true;
            if (d is FrameworkElement { Cursor: { } c } && c != Cursors.Arrow) return true;
        }
        return false;
    }

    private const int GWL_STYLE = -16, WM_NCHITTEST = 0x0084, HTCAPTION = 2;
    private const uint WM_GETICON = 0x007F, WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0;
    private const long WS_SYSMENU = 0x80000;
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);
}
