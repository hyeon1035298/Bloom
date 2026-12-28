using System;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ocr;

/// The area 화면 녹화 records, shown on the screen and never in the video. Before it starts, the rest of the screen is
/// dimmed (which also keeps clicks off the apps around it) and a line in the accent runs round the area; while it
/// records the dim goes and the line turns red. Two plain popups (ColorPopup), as they span monitors of any scale. The
/// line lies outside the area, and both are kept out of screen captures.
internal sealed class RecordingFrame
{
    private readonly ScreenRect area;
    private readonly int thickness;
    private IntPtr shade, line;

    public RecordingFrame(ScreenRect area)
    {
        this.area = area;
        var center = new Win32.POINT { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 };
        IntPtr mon = Win32.MonitorFromPoint(center, Win32.MONITOR_DEFAULTTONEAREST);
        if (Win32.GetDpiForMonitor(mon, 0, out uint dpi, out _) != 0 || dpi == 0) dpi = 96;
        thickness = Thickness(dpi / 96.0);
    }

    /// The line's width in pixels: 2 DIPs at the area's scale, never under 2 px.
    internal static int Thickness(double scale) => Math.Max(2, (int)Math.Round(2 * scale));

    /// Dimmed around the area, the accent line round it.
    public void Show(Color accent)
    {
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77), vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        shade = Popup(Color.FromRgb(0, 0, 0), vx, vy, vw, vh, 0x70, clickThrough: false, Hole(vw, vh, area.X - vx, area.Y - vy, area.Width, area.Height));
        line = Line(accent);
    }

    /// Recording: no dim, the line red.
    public void Recording(Color red)
    {
        Close();
        line = Line(red);
    }

    public void Close()
    {
        ColorPopup.Destroy(ref shade);
        ColorPopup.Destroy(ref line);
    }

    private IntPtr Line(Color c)
    {
        int t = thickness;
        int w = area.Width + 2 * t, h = area.Height + 2 * t;
        return Popup(c, area.X - t, area.Y - t, w, h, 0xFF, clickThrough: true, Hole(w, h, t, t, area.Width, area.Height));
    }

    /// A `w` × `h` region with the given rectangle cut out of it (the system owns it once set).
    private static IntPtr Hole(int w, int h, int x, int y, int hw, int hh)
    {
        IntPtr all = CreateRectRgn(0, 0, w, h), hole = CreateRectRgn(x, y, x + hw, y + hh);
        _ = CombineRgn(all, all, hole, 4 /* RGN_DIFF */);
        Win32.DeleteObject(hole);
        return all;
    }

    private static IntPtr Popup(Color c, int x, int y, int w, int h, byte alpha, bool clickThrough, IntPtr region)
    {
        IntPtr hwnd = ColorPopup.Make(c, x, y, w, h, alpha, clickThrough);
        if (hwnd == IntPtr.Zero)
        {
            Win32.DeleteObject(region);
            return IntPtr.Zero;
        }
        if (SetWindowRgn(hwnd, region, false) == 0) Win32.DeleteObject(region);
        Win32.HideFromCapture(hwnd);
        Win32.ShowWindow(hwnd, Win32.SW_SHOWNOACTIVATE);
        return hwnd;
    }

    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
}
