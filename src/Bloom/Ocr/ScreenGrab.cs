using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Bloom.Native;
using PixelRow = System.Numerics.Vector<uint>;

namespace Bloom.Ocr;

/// Screen pictures for OCR: the whole desktop frozen for a pick (ScreenGrab.Pick.cs), and later grabs of the same
/// rectangle for live mode.
internal static partial class ScreenGrab
{
    /// The screen's pixels in this rectangle (BGRA, opaque). Windows marked excluded from capture
    /// (our live-translation panel) are not in it.
    public static byte[]? Grab(ScreenRect r) => Capture(r, bits =>
    {
        var px = new byte[r.Width * r.Height * 4];
        Marshal.Copy(bits, px, 0, px.Length);
        return px;
    });

    /// The same into `buffer`, its first Width × Height × 4 bytes: the array is made only when there is none or it is too
    /// small, so a reader of one area again and again (실시간 번역, every second or two) makes it once. False when the
    /// screen can't be read.
    public static bool Grab(ScreenRect r, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ref byte[]? buffer)
    {
        int length = r.Width * r.Height * 4;
        byte[] into = buffer is { } had && had.Length >= length ? had : new byte[length];
        if (Capture(r, bits =>
            {
                Marshal.Copy(bits, into, 0, length);
                return into;
            }) is null) return false;
        buffer = into;
        return true;
    }

    /// The whole desktop for the picker, from the screen's bitmap straight into WPF's own copy: no desktop-sized array
    /// on the managed heap, whose room the GC kept long after Lens closed (28 MB for two 2560x1440 monitors).
    internal static WriteableBitmap? GrabDesktop(ScreenRect r) => Capture(r, bits => DesktopPicture(bits, r.Width, r.Height));

    /// WPF's own copy of the BGRA pixels at `pixels` (that memory may go as soon as this returns), written before it is
    /// first drawn, never after and never frozen; it belongs to the thread that made it. Not BitmapSource.Create: WPF
    /// holds that one's native copy through handles it keeps nowhere (CachedBitmap.InitFromMemoryPtr,
    /// DUCECompatiblePtr), so only a GC let it go; a WriteableBitmap keeps all of them in its fields, for LetGo (frozen,
    /// it turns into the first kind).
    /// Pbgra32, the same bytes for opaque pixels: Bgra32 is not a format WPF's renderer draws, so it kept a converted
    /// copy of the whole picture beside it.
    internal static WriteableBitmap DesktopPicture(IntPtr pixels, int width, int height)
    {
        var picture = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        picture.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * height * 4, width * 4);
        return picture;
    }

    /// `part` of the desktop picture (its pixels), filling its parent, pixel for pixel. A brush over the picture itself,
    /// not a CroppedBitmap: that would be one more object holding the picture's native copy, which LetGo can't reach.
    internal static Rectangle Frozen(BitmapSource desktop, Int32Rect part)
    {
        var brush = new ImageBrush(desktop) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(part.X, part.Y, part.Width, part.Height), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        var fill = new Rectangle { Fill = brush };
        RenderOptions.SetBitmapScalingMode(fill, BitmapScalingMode.NearestNeighbor);
        return fill;
    }

    /// WPF has no Dispose for a picture: the desktop's two native buffers (56 MB for two 2560x1440 monitors) went only
    /// when a GC ran their finalizers, minutes later or not until the next trim. Once its windows are closed, its
    /// handles are closed here and the memory goes at once, or when the renderer lets go of its own reference (counted,
    /// so never under its feet). The picture must not be read or drawn after this.
    internal static void LetGo(WriteableBitmap picture)
    {
        foreach (var field in PictureHandles)
            if (field.GetValue(picture) is SafeHandle h) h.Dispose();
    }

    // the back buffer (also the picture's WIC source and its lock object) and the double-buffered bitmap holding the
    // front one; a WPF without these fields leaves them to the GC, as before
    private static readonly FieldInfo[] PictureHandles = new[]
        {
            (typeof(BitmapSource), "_wicSource"), (typeof(BitmapSource), "_syncObject"),
            (typeof(WriteableBitmap), "_pBackBuffer"), (typeof(WriteableBitmap), "_pDoubleBufferedBitmap"),
        }
        .Select(f => f.Item1.GetField(f.Item2, BindingFlags.NonPublic | BindingFlags.Instance))
        .OfType<FieldInfo>()
        .ToArray();

    /// The screen's pixels in `r`, made opaque, handed to `use` in GDI's bitmap, which is gone once `use` returns.
    private static T? Capture<T>(ScreenRect r, Func<IntPtr, T> use) where T : class
    {
        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        IntPtr mem = Win32.CreateCompatibleDC(screen);
        var bi = new Win32.BITMAPINFOHEADER { biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(), biWidth = r.Width, biHeight = -r.Height, biPlanes = 1, biBitCount = 32 };
        IntPtr bmp = Win32.CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        try
        {
            if (bmp == IntPtr.Zero) return null;
            IntPtr old = Win32.SelectObject(mem, bmp);
            bool ok = Win32.BitBlt(mem, 0, 0, r.Width, r.Height, screen, r.X, r.Y, 0x00CC0020 | 0x40000000 /* SRCCOPY | CAPTUREBLT */);
            Win32.SelectObject(mem, old);
            if (!ok) return null;
            Opaque(bits, r.Width * r.Height);
            return use(bits);
        }
        finally
        {
            if (bmp != IntPtr.Zero) Win32.DeleteObject(bmp);
            Win32.DeleteDC(mem);
            _ = Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// BitBlt leaves every alpha byte 0: each pixel made opaque where it lies.
    internal static unsafe void Opaque(IntPtr bits, int pixels)
    {
        // A whole desktop on every pick. Set several alpha bytes at once, still in the capture's buffer.
        const uint alpha = 0xFF000000;
        var data = new Span<uint>((void*)bits, pixels);
        if (System.Numerics.Vector.IsHardwareAccelerated)
        {
            var rows = MemoryMarshal.Cast<uint, PixelRow>(data);
            var mask = new PixelRow(alpha);
            foreach (ref var row in rows) row |= mask;
            data = data[(rows.Length * PixelRow.Count)..];
        }
        foreach (ref uint pixel in data) pixel |= alpha;
    }

    internal static byte[] Crop(BitmapSource src, int x, int y, int w, int h)
    {
        var dst = new byte[w * h * 4];
        // Coordinates are physical desktop pixels, independent of each overlay's DIP scale.
        src.CopyPixels(new Int32Rect(x, y, w, h), dst, w * 4, 0);
        return dst;
    }

    public static byte[] Crop(byte[] src, int srcWidth, int x, int y, int w, int h)
    {
        var dst = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(src, ((y + row) * srcWidth + x) * 4, dst, row * w * 4, w * 4);
        return dst;
    }

    /// The pixels as the OCR engine in use reads them best: Windows' reads small screen text better twice as large (its
    /// model was trained on bigger glyphs), RapidOCR at its own size (Ocr.UpscalesSmallText). `scale` = picture / screen.
    public static (byte[] bgra, int width, int height, double scale) ForOcr(byte[] bgra, int width, int height) =>
        Ocr.UpscalesSmallText ? Twice(bgra, width, height) : (bgra, width, height, 1);

    /// Small pictures (600 pixels high or less) twice as large; larger ones as they are.
    public static (byte[] bgra, int width, int height, double scale) Twice(byte[] bgra, int width, int height)
    {
        if (height > 600 || width * 2 > 4000 || height * 2 > 4000) return (bgra, width, height, 1);
        var src = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var big = new TransformedBitmap(src, new ScaleTransform(2, 2));
        var px = new byte[width * 2 * height * 2 * 4];
        big.CopyPixels(px, width * 2 * 4, 0);
        return (px, width * 2, height * 2, 2);
    }
}
