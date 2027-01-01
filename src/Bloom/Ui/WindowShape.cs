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

/// A normal window that draws its own caption (설정, AI 채팅), in both styles: drawn to its edges (WindowChrome), its
/// surface Bloom's glass (WindowGlass, one piece at the style's window radius), maximized square and kept inside the work
/// area. Its top band (the caption the window asks for in the style shown) is the handle to drag, snap and
/// double-click it by wherever nothing there takes the mouse (a control, a field, anything with a hand or text cursor,
/// or what is marked hit-test visible in the chrome, as the window buttons are). A switch of style or theme while it is
/// open cuts and tints the glass again. The window's surfaces are its own to paint (WindowCaption), by what Fill
/// says the glass leaves to it.
internal sealed class WindowShape
{
    /// The edges that size the window (dip), as the launcher's and the document windows'.
    private const double ResizeBorder = 6;

    private readonly Window w;
    private readonly Panel root;
    private readonly Func<double> band; // the band along the top that drags the window (dip, at Bloom's 크기 1)
    private bool on;

    /// `band`: the caption's height in the style shown.
    public WindowShape(Window w, Panel root, Func<double> band)
    {
        this.w = w;
        this.root = root;
        this.band = band;
        w.StateChanged += (_, _) => Fit();
        w.LocationChanged += (_, _) => Fit();
    }

    private IntPtr Handle => new WindowInteropHelper(w).Handle;

    /// What the window paints under its content itself: nothing where the glass shows, its own solid ground on a QA
    /// picture or a broken glass. Solid until Apply has run on a window with a handle.
    public SheetFill Fill { get; private set; } = SheetFill.Solid;

    /// The window in the style and theme now (its SourceInitialized and every Theme.Changed, which a switch of style
    /// raises too).
    public void Apply()
    {
        IntPtr hwnd = Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!on) Enter(hwnd);
        // QA pictures (an off-screen window, WPF's drawing only) and a broken glass: the window draws its own surface
        bool offscreen = OnMonitor.Offstage(w.Left);
        Fill = offscreen ? SheetPaint.Alone : WindowGlass.Apply(w, Theme.P.Dark, Theme.Acrylic, (x, y, zoomed) => WindowGlass.Whole(hwnd, x, y, zoomed, Radii.Window));
        Fit();
    }

    private void Enter(IntPtr hwnd)
    {
        on = true;
        WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(ResizeBorder), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        // no system menu: over the glass DWM would paint its own caption buttons (DocWindow); the minimize and maximize
        // boxes and the sizing frame stay, which Windows' snapping goes by
        SetStyle(hwnd, Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64() & ~WS_SYSMENU);
        HwndSource.FromHwnd(hwnd)?.AddHook(DragHook); // after WindowChrome's: asked first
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

    /// The window goes with the mouse from a press on a part of the band that takes it (a search box's empty part), as one on
    /// the caption itself makes it: it comes off a maximized screen and snaps at an edge.
    public void Drag()
    {
        IntPtr hwnd = Handle;
        if (hwnd == IntPtr.Zero || Mouse.LeftButton != MouseButtonState.Pressed) return;
        Mouse.Capture(null);
        Win32.GetCursorPos(out var at);
        Win32.SendMessage(hwnd, Win32.WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), new IntPtr((at.Y << 16) | (at.X & 0xFFFF)));
        Win32.SendMessage(hwnd, Win32.WM_LBUTTONUP, IntPtr.Zero, IntPtr.Zero); // the move took the button's release from WPF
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
            return p.Y >= 0 && p.Y <= band() && !TakesMouse(root.InputHitTest(p) as DependencyObject);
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
    private const long WS_SYSMENU = 0x80000;
}
