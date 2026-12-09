using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Lab;

/// A copy of the reference with a 10 % grid and its marks (10 … 90 along the top and the left edge), so the AI reads
/// positions and sizes off it as fractions of the picture. Needs the UI thread.
internal static class GridCopy
{
    /// The copy's longest side is brought down to this: a model reads no more than that.
    public const int LongSideMax = 1600;

    private const int Divisions = 10;
    private static readonly Color Ink = Color.FromRgb(255, 0, 80);

    /// Writes the copy as a PNG to `outPng`; false when the picture does not decode.
    public static bool Write(string reference, string outPng)
    {
        BitmapSource source;
        try
        {
            using var fs = File.OpenRead(reference);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            source = frame;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or OverflowException or InvalidOperationException)
        {
            return false;
        }
        double k = Math.Min(1, (double)LongSideMax / Math.Max(source.PixelWidth, source.PixelHeight));
        int w = Math.Max(1, (int)Math.Round(source.PixelWidth * k)), h = Math.Max(1, (int)Math.Round(source.PixelHeight * k));
        var pen = new Pen(new SolidColorBrush(Ink), 1);
        pen.Freeze();
        var ink = new SolidColorBrush(Ink);
        ink.Freeze();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(source, new Rect(0, 0, w, h));
            var type = new Typeface("Segoe UI");
            for (int i = 1; i < Divisions; i++)
            {
                double x = Math.Round((double)w * i / Divisions) + 0.5, y = Math.Round((double)h * i / Divisions) + 0.5;
                dc.DrawLine(pen, new Point(x, 0), new Point(x, h));
                dc.DrawLine(pen, new Point(0, y), new Point(w, y));
                string mark = (i * 10).ToString(CultureInfo.InvariantCulture);
                dc.DrawText(Mark(mark, type, ink), new Point(x + 3, 3));
                dc.DrawText(Mark(mark, type, ink), new Point(3, y + 3));
            }
        }
        var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var fsOut = File.Create(outPng);
        encoder.Save(fsOut);
        return true;
    }

    private static FormattedText Mark(string text, Typeface type, Brush ink) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, 14, ink, 1);
}
