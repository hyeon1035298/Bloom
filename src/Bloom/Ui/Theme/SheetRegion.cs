using System;
using System.Runtime.InteropServices;
using Bloom.Native;

namespace Bloom.Ui;

/// A window cut to its glass sheet by a window region: outside it (the rounded corners) the window is not there at all,
/// so a click there goes to whatever is behind, in any program. A region is aliased, so it only cuts where nothing of
/// the window's own is drawn: the antialiased edge is the glass's (GlassSheet), under the window. `grow` px more round
/// the sheet keeps a window's own antialiased edge (the sheet drawn in WPF when the glass can't be) whole. Maximized:
/// cut to its monitor's work area.
internal static class SheetRegion
{
    public static void Set(IntPtr hwnd, SheetShape shape, bool zoomed, int grow = 0)
    {
        if (zoomed)
        {
            ToWorkArea(hwnd);
            return;
        }
        int d = (int)MathF.Round(2 * (shape.Radius + grow));
        // CreateRoundRectRgn leaves out its right and bottom edges: one more takes the sheet's last pixels in
        IntPtr sheet = CreateRoundRectRgn(-grow, -grow, (int)MathF.Round(shape.Width) + grow + 1, (int)MathF.Round(shape.Height) + grow + 1, d, d);
        if (SetWindowRgn(hwnd, sheet, true) == 0) Win32.DeleteObject(sheet); // the window owns it once set
    }

    /// A maximized window hangs its frame's width past its monitor's work area on every side; cut to the work area so
    /// that overhang never shows on the monitor next to it.
    private static void ToWorkArea(IntPtr hwnd)
    {
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetWindowRect(hwnd, out var r) || !Win32.GetMonitorInfo(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST), ref info))
        {
            Clear(hwnd);
            return;
        }
        var work = info.rcWork;
        IntPtr rgn = CreateRectRgn(work.Left - r.Left, work.Top - r.Top, work.Right - r.Left, work.Bottom - r.Top);
        if (SetWindowRgn(hwnd, rgn, true) == 0) Win32.DeleteObject(rgn);
    }

    /// The whole window again.
    public static void Clear(IntPtr hwnd) => _ = SetWindowRgn(hwnd, IntPtr.Zero, true);

    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
}
