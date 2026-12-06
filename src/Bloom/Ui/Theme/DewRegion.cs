using System;
using System.Runtime.InteropServices;
using Bloom.Native;

namespace Bloom.Ui;

/// A window cut to its glass pieces by a window region: outside them (the gap between the launcher's capsule and panel,
/// the rounded corners) the window is not there at all, so a click there goes to whatever is behind, in any program.
/// A region is aliased, so it only cuts where nothing of the window's own is drawn: the antialiased edges are the
/// glass's (DewChrome), under the window. `grow` px more round each piece keeps a window's own antialiased edge (the
/// pieces drawn in WPF when the glass can't be) whole. Maximized: cut to its monitor's work area.
internal static class DewRegion
{
    public static void Set(IntPtr hwnd, DewShape shape, bool zoomed, int grow = 0)
    {
        if (zoomed)
        {
            ToWorkArea(hwnd);
            return;
        }
        if (shape.Pieces.Count == 0)
        {
            Clear(hwnd);
            return;
        }
        IntPtr all = CreateRectRgn(0, 0, 0, 0);
        foreach (var p in shape.Pieces)
        {
            int x = (int)MathF.Round(p.X) - grow, y = (int)MathF.Round(p.Y) - grow, d = (int)MathF.Round(2 * (p.Radius + grow));
            // CreateRoundRectRgn leaves out its right and bottom edges: one more takes the piece's last pixels in
            IntPtr one = CreateRoundRectRgn(x, y, x + (int)MathF.Round(p.Width) + 2 * grow + 1, y + (int)MathF.Round(p.Height) + 2 * grow + 1, d, d);
            _ = CombineRgn(all, all, one, RGN_OR);
            Win32.DeleteObject(one);
        }
        if (SetWindowRgn(hwnd, all, true) == 0) Win32.DeleteObject(all); // the window owns it once set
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

    private const int RGN_OR = 2;

    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
}
