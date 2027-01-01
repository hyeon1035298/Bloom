using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// Bloom's glass for a window, one sheet in both styles: no DWM corners, border or backdrop (DWM's corner is one ~8 px
/// radius), the frame extended over the whole window with its clear pixels showing what is under it, the glass under it
/// (OwnGlass.Show) and the window cut to the sheet (SheetRegion), so its corners let clicks through.
internal static class WindowGlass
{
    private sealed class Cut(Func<int, int, bool, SheetShape> shape, int grow)
    {
        public Func<int, int, bool, SheetShape> Shape = shape;
        public int Grow = grow; // px the region reaches past the sheet (SheetFill.Solid: the window's own antialiased edge)
        public HwndSourceHook? Hook;
        public (int W, int H, bool Zoomed, float Scale) For = (-1, -1, false, 0);
    }

    private static readonly Dictionary<IntPtr, Cut> cuts = [];

    /// Whether `hwnd` lies on Bloom's glass (Apply ran for it).
    public static bool Has(IntPtr hwnd) => cuts.ContainsKey(hwnd);

    /// The glass for `w`, cut to the sheet `shape` gives at its size; what the window paints of the sheet itself
    /// (SheetFill). `acrylic` false: the sheet in the theme's solid colour, with the same rim, line and shadow. `ground`: the
    /// window draws all of the sheet itself, up to its edge, on one of this colour.
    public static SheetFill Apply(Window w, bool dark, bool acrylic, Func<int, int, bool, SheetShape> shape, Color? ground = null)
    {
        IntPtr hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero || SheetPaint.GlassUnder) return SheetPaint.Alone;
        int v = dark ? 1 : 0;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref v, 4);
        int corner = DWMWCP_DONOTROUND;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        int noAnim = 1;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, ref noAnim, 4);
        int none = Win32.DWMWA_COLOR_NONE;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_BORDER_COLOR, ref none, 4);
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_CAPTION_COLOR, ref none, 4);
        var fill = OwnGlass.Show(w, hwnd, dark, shape, ground ?? (acrylic ? null : Theme.P.Solid.Color)) ? SheetFill.None : SheetFill.Solid;
        if (fill == SheetFill.Solid) OwnGlass.SeeThrough(hwnd, true); // no glass: the corners still show what is behind
        int backdrop = Win32.DWMSBT_NONE;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4);
        var m = new Win32.MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        _ = Win32.DwmExtendFrameIntoClientArea(hwnd, ref m);
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target } source)
        {
            target.BackgroundColor = Colors.Transparent;
            CutTo(hwnd, source, shape, fill == SheetFill.Solid || ground is not null ? 1 : 0);
        }
        return fill;
    }

    /// The sheet filling a window of `w` × `h` px (`hwnd`'s DPI × Bloom's 크기) at `radius` (Radii.Window, Small), in dip;
    /// square when maximized.
    public static SheetShape Whole(IntPtr hwnd, int w, int h, bool zoomed, double radius) => SheetShape.Whole(w, h, zoomed, Scale(hwnd), radius);

    /// The scale a window is laid out at: its monitor's DPI × Bloom's 크기.
    public static float Scale(IntPtr hwnd) => (float)(ToolDock.Dpi(hwnd) * Theme.Scale);

    /// The window cut to its sheet now and whenever its size, maximized state or scale changes.
    private static void CutTo(IntPtr hwnd, HwndSource source, Func<int, int, bool, SheetShape> shape, int grow)
    {
        if (!cuts.TryGetValue(hwnd, out var cut))
        {
            cut = new Cut(shape, grow);
            cuts[hwnd] = cut;
            cut.Hook = (IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
            {
                if (msg == WM_WINDOWPOSCHANGED) Now(h, cut, false);
                return IntPtr.Zero;
            };
            source.AddHook(cut.Hook);
            source.Disposed += (_, _) => cuts.Remove(hwnd);
        }
        cut.Shape = shape;
        cut.Grow = grow;
        Now(hwnd, cut, true);
    }

    private static void Now(IntPtr hwnd, Cut cut, bool always)
    {
        if (!Win32.GetWindowRect(hwnd, out var r)) return;
        var key = (r.Right - r.Left, r.Bottom - r.Top, IsZoomed(hwnd), Scale(hwnd));
        if (!always && key == cut.For) return;
        cut.For = key;
        SheetRegion.Set(hwnd, cut.Shape(key.Item1, key.Item2, key.Item3), key.Item3, cut.Grow);
    }

    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int DWMWCP_DONOTROUND = 1;

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
}
