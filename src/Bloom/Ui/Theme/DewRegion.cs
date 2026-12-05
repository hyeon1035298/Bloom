using System;
using System.Runtime.InteropServices;
using Bloom.Native;

namespace Bloom.Ui;

/// A window cut to its 이슬 pieces by a window region: outside them (the gap between the launcher's capsule and panel,
/// the rounded corners) the window is not there at all, so a click there goes to whatever is behind, in any program.
/// A region is aliased, so it only cuts where nothing of the window's own is drawn: the antialiased edges are the
/// glass's (DewChrome), under the window. `grow` px more round each piece keeps a window's own antialiased edge (the
/// pieces drawn in WPF when the glass can't be) whole. Maximized: no region (the window is cut by its monitor).
internal static class DewRegion
{
    public static void Set(IntPtr hwnd, DewShape shape, bool zoomed, int grow = 0)
    {
        if (zoomed || shape.Pieces.Count == 0)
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

    /// The whole window again.
    public static void Clear(IntPtr hwnd) => _ = SetWindowRgn(hwnd, IntPtr.Zero, true);

    private const int RGN_OR = 2;

    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
}
