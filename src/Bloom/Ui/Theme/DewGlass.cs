using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// Bloom's glass for a window, in both styles (the default style's windows are one piece, 이슬's launcher two): no DWM
/// corners, border or backdrop (DWM's corner is one ~8 px radius, and its acrylic would fill the gaps between pieces),
/// the frame extended over the whole window with its clear pixels showing what is under it, the glass under it
/// (OwnGlass.Show) and the window cut to its pieces (DewRegion), so the gaps and corners let clicks through. Leave
/// takes all of it back, for a window that wears Windows' own title bar in the default style (DewWindowShape) or whose
/// pieces change kind (the launcher's style switch): a window that never had the glass finds nothing to undo.
internal static class DewGlass
{
    private sealed class Cut(Func<int, int, bool, DewShape> shape, int grow)
    {
        public Func<int, int, bool, DewShape> Shape = shape;
        public int Grow = grow; // px the region reaches past the pieces (DewFill.Solid: the window's own antialiased edge)
        public HwndSourceHook? Hook;
        public (int W, int H, bool Zoomed, float Scale) For = (-1, -1, false, 0);
    }

    private static readonly Dictionary<IntPtr, Cut> cuts = [];

    // the windows whose closing is listened for: once each, however often they come into 이슬 and leave it again
    private static readonly HashSet<IntPtr> watched = [];

    /// Whether `hwnd` is dressed in 이슬 now (Apply ran and Leave has not).
    public static bool Has(IntPtr hwnd) => cuts.ContainsKey(hwnd);

    /// The glass for `w`, cut to the pieces `shape` gives at its size; what the window paints in its pieces itself
    /// (DewFill). `acrylic` false: the pieces in the theme's solid colour, with the same rim, line and shadow.
    public static DewFill Apply(Window w, bool dark, bool acrylic, Func<int, int, bool, DewShape> shape)
    {
        IntPtr hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return DewFill.Solid;
        int v = dark ? 1 : 0;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref v, 4);
        int corner = DWMWCP_DONOTROUND;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
        int noAnim = 1;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, ref noAnim, 4);
        int none = Win32.DWMWA_COLOR_NONE;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_BORDER_COLOR, ref none, 4);
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_CAPTION_COLOR, ref none, 4);
        var fill = OwnGlass.Show(w, hwnd, dark, shape, solid: !acrylic) ? DewFill.None : DewFill.Solid;
        if (fill == DewFill.Solid) OwnGlass.SeeThrough(hwnd, true); // no glass: the gaps and corners still show what is behind
        int backdrop = Win32.DWMSBT_NONE;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4);
        var m = new Win32.MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        _ = Win32.DwmExtendFrameIntoClientArea(hwnd, ref m);
        if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target } source)
        {
            target.BackgroundColor = Colors.Transparent;
            CutTo(hwnd, source, shape, fill == DewFill.Solid ? 1 : 0);
        }
        return fill;
    }

    /// The window without the glass: uncut, its own glass's window gone, no longer followed. Nothing for a window that
    /// had none.
    public static void Leave(IntPtr hwnd)
    {
        if (!cuts.Remove(hwnd, out var cut)) return;
        if (cut.Hook is not null) HwndSource.FromHwnd(hwnd)?.RemoveHook(cut.Hook);
        DewRegion.Clear(hwnd);
        OwnGlass.Leave(hwnd);
        OwnGlass.SeeThrough(hwnd, false);
        // the frame back to unextended: DWM takes the same margins again as no change, and a window switched back while
        // on screen kept its clear pixels opaque until they changed (measured on the launcher)
        var none = new Win32.MARGINS();
        _ = Win32.DwmExtendFrameIntoClientArea(hwnd, ref none);
    }

    /// One piece filling a window of `w` × `h` px (`hwnd`'s DPI × Bloom's 크기) at the style's window radius
    /// (Radii.GlassWindow); square when maximized.
    public static DewShape Whole(IntPtr hwnd, int w, int h, bool zoomed) => DewShape.Whole(w, h, zoomed, Scale(hwnd), Radii.GlassWindow);

    /// The scale a window's pieces are laid out at: its monitor's DPI × Bloom's 크기.
    public static float Scale(IntPtr hwnd) => (float)(ToolDock.Dpi(hwnd) * Theme.Scale);

    /// The window cut to its pieces now and whenever its size, maximized state or scale changes.
    private static void CutTo(IntPtr hwnd, HwndSource source, Func<int, int, bool, DewShape> shape, int grow)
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
            if (watched.Add(hwnd))
                source.Disposed += (_, _) =>
                {
                    cuts.Remove(hwnd);
                    watched.Remove(hwnd);
                };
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
        DewRegion.Set(hwnd, cut.Shape(key.Item1, key.Item2, key.Item3), key.Item3, cut.Grow);
    }

    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int DWMWCP_DONOTROUND = 1;

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
}
