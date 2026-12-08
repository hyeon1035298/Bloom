using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ui;

namespace Bloom.Ocr;

/// 화면 캡처's pen and highlighter cursors: a pen (a highlighter) drawn on a slant, its tip in the ink's colour, with the
/// hot spot on the tip, so the line starts where the tip is. The same picture for every size: the size is not shown
/// here but in the line itself (the old cursor, InkCanvas' dot of the pen's size, was a 2 px speck for the thin pen).
/// A white body with a light and a dark outline, so it shows on light, dark and busy screens alike.
internal static class PenCursor
{
    /// The cursor's square in DIPs, and where the tip is in it.
    private const double Box = 26;
    private static readonly Point PenTip = new(2, 24), MarkTip = new(2.6, 23.4);

    private static readonly Geometry PenBody = Geometry.Parse("M2 24l1.6-5.6L18.2 3.8a2.6 2.6 0 0 1 3.7 0l.3.3a2.6 2.6 0 0 1 0 3.7L7.6 22.4z");
    private static readonly Geometry PenNib = Geometry.Parse("M2 24l1.6-5.6 4 4z");
    private static readonly Geometry PenBand = Geometry.Parse("M16.4 5.6l4 4");
    // the highlighter: a wider body and a flat, slanted nib
    private static readonly Geometry MarkBody = Geometry.Parse("M1.2 22.2L3.8 24.8L9 21.6L22 8.6a2.4 2.4 0 0 0 0-3.4L20.8 4a2.4 2.4 0 0 0-3.4 0L4.4 17z");
    private static readonly Geometry MarkNib = Geometry.Parse("M1.2 22.2L3.8 24.8L9 21.6L4.4 17z");
    private static readonly Geometry MarkBand = Geometry.Parse("M15.4 6L20 10.6");

    private static readonly Pen Halo = Frozen(new Pen(Frozen(Palette.OffWhite), 3.2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Pen Outline = Frozen(new Pen(Frozen(Color.FromRgb(0x1E, 0x19, 0x1C)), 1.1) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Brush Body = Frozen(Palette.OffWhite);

    // one per ink, tool and screen scale; a handful in a session, kept (a Cursor holds a system handle while in use)
    private static readonly Dictionary<(Color ink, bool mark, int scale), Cursor> Made = new();

    /// The pen's (`mark`: the highlighter's) cursor in `ink`, for a screen at `scale` (DPI / 96).
    public static Cursor For(Color ink, bool mark, double scale)
    {
        int key = (int)Math.Round(Math.Max(1, scale) * 100);
        if (Made.TryGetValue((ink, mark, key), out var made)) return made;
        try
        {
            made = Make(ink, mark, key / 100.0);
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException)
        {
            Core.Log.Error("pen cursor", e);
            made = Cursors.Pen; // Windows' own pen, should the picture not become a cursor
        }
        Made[(ink, mark, key)] = made;
        return made;
    }

    private static Cursor Make(Color ink, bool mark, double scale)
    {
        var (px, size, hx, hy) = Picture(ink, mark, scale);
        return new Cursor(new MemoryStream(CurFile(px, size, hx, hy)), true);
    }

    /// The cursor's picture: straight-alpha BGRA, `size` square, and its hot spot (the tip).
    internal static (byte[] bgra, int size, int hotX, int hotY) Picture(Color ink, bool mark, double scale)
    {
        int size = (int)Math.Ceiling(Box * scale);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            var (body, nib, band) = mark ? (MarkBody, MarkNib, MarkBand) : (PenBody, PenNib, PenBand);
            dc.DrawGeometry(null, Halo, body);
            dc.DrawGeometry(Body, Outline, body);
            dc.DrawGeometry(Frozen(ink), Outline, nib);
            dc.DrawGeometry(null, Outline, band);
        }
        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        // a cursor's 32-bit picture is straight (not premultiplied) alpha
        var straight = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
        var px = new byte[size * size * 4];
        straight.CopyPixels(px, size * 4, 0);
        var tip = mark ? MarkTip : PenTip;
        int hx = Math.Clamp((int)Math.Round(tip.X * scale), 0, size - 1), hy = Math.Clamp((int)Math.Round(tip.Y * scale), 0, size - 1);
        return (px, size, hx, hy);
    }

    /// A .cur file holding one 32-bit picture (`bgra`, `size` square, top row first) with its hot spot.
    internal static byte[] CurFile(byte[] bgra, int size, int hotX, int hotY)
    {
        int maskStride = (size + 31) / 32 * 4; // the AND mask: 1 bit a pixel, rows padded to 32 bits, all 0 (alpha decides)
        int dib = 40 + bgra.Length + maskStride * size;
        using var ms = new MemoryStream(6 + 16 + dib);
        using var w = new BinaryWriter(ms);
        // ICONDIR: reserved, type 2 (cursor), one image
        w.Write((ushort)0);
        w.Write((ushort)2);
        w.Write((ushort)1);
        // ICONDIRENTRY: width and height (0 = 256), colours, reserved, hot spot, size, offset
        w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)0);
        w.Write((byte)0);
        w.Write((ushort)hotX);
        w.Write((ushort)hotY);
        w.Write(dib);
        w.Write(6 + 16);
        // BITMAPINFOHEADER: the height counts the picture and its mask
        w.Write(40);
        w.Write(size);
        w.Write(size * 2);
        w.Write((ushort)1);
        w.Write((ushort)32);
        w.Write(0);
        w.Write(bgra.Length + maskStride * size);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        for (int y = size - 1; y >= 0; y--) w.Write(bgra, y * size * 4, size * 4); // bottom row first
        w.Write(new byte[maskStride * size]);
        w.Flush();
        return ms.ToArray();
    }

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    private static SolidColorBrush Frozen(Color c) => Frozen(new SolidColorBrush(c));
}
