using System;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Native;

/// A still picture of another program's window, scaled down to the size it is shown in. Windows draws the whole window
/// into memory for it and the window's own program may have to help, so this belongs on a thread that may wait.
internal static class WindowPicture
{
    /// How long a window may take to answer that it lives, in ms.
    private const uint AnswerMs = 150;

    /// The window as it is composed, covered or not, filling `width` × `height` pixels: what is over at its bottom or at
    /// its sides is left out. null for a minimized window, one that does not answer, and one that gives only a plane of
    /// one colour (what a protected window or one that never drew gives).
    public static BitmapSource? Take(IntPtr hwnd, int width, int height)
    {
        if (width <= 0 || height <= 0 || Win32.IsIconic(hwnd) || Win32.IsHungAppWindow(hwnd)) return null;
        if (Win32.SendMessageTimeout(hwnd, Win32.WM_NULL, IntPtr.Zero, IntPtr.Zero, Win32.SMTO_ABORTIFHUNG, AnswerMs, out _) == IntPtr.Zero) return null;
        if (!Win32.GetWindowRect(hwnd, out var whole)) return null;
        var seen = Win32.SeenBounds(hwnd) ?? whole;
        int seenWide = seen.Right - seen.Left, seenHigh = seen.Bottom - seen.Top;
        if (seenWide <= 0 || seenHigh <= 0) return null;
        double shrink = Math.Max((double)width / seenWide, (double)height / seenHigh);
        int partWide = Math.Min(seenWide, (int)Math.Round(width / shrink)), partHigh = Math.Min(seenHigh, (int)Math.Round(height / shrink));
        int left = seen.Left - whole.Left + ((seenWide - partWide) / 2), top = seen.Top - whole.Top;

        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        try
        {
            using var large = new Canvas(screen, whole.Right - whole.Left, whole.Bottom - whole.Top);
            using var small = new Canvas(screen, width, height);
            if (!large.Made || !small.Made || !PrintWindow(hwnd, large.Dc, PW_RENDERFULLCONTENT)) return null;
            _ = SetStretchBltMode(small.Dc, HALFTONE);
            if (!StretchBlt(small.Dc, 0, 0, width, height, large.Dc, left, top, partWide, partHigh, SRCCOPY)) return null;
            return small.Read();
        }
        finally
        {
            _ = Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// Memory to draw in, 32 bits a pixel, its first line at the top.
    private sealed class Canvas : IDisposable
    {
        private readonly int width, height;
        private readonly IntPtr picture, before, bits;
        public readonly IntPtr Dc;

        public Canvas(IntPtr like, int width, int height)
        {
            (this.width, this.height) = (width, height);
            Dc = Win32.CreateCompatibleDC(like);
            var info = new Win32.BITMAPINFOHEADER { biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
            picture = Win32.CreateDIBSection(like, ref info, 0, out bits, IntPtr.Zero, 0);
            if (Made) before = Win32.SelectObject(Dc, picture);
        }

        public bool Made => Dc != IntPtr.Zero && picture != IntPtr.Zero;

        public BitmapSource? Read()
        {
            _ = GdiFlush();
            var pixels = new int[width * height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            if (Array.TrueForAll(pixels, p => p == pixels[0])) return null;
            var read = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            read.Freeze();
            return read;
        }

        public void Dispose()
        {
            if (Made) Win32.SelectObject(Dc, before);
            if (picture != IntPtr.Zero) Win32.DeleteObject(picture);
            if (Dc != IntPtr.Zero) Win32.DeleteDC(Dc);
        }
    }

    private const int HALFTONE = 4;
    private const uint PW_RENDERFULLCONTENT = 2, SRCCOPY = 0x00CC0020;

    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
