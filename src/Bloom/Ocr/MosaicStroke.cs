using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ocr;

/// A rectangular pen tip for hit testing and history. The blocks lie under all ink, including
/// InkCanvas' highlighters: a child of the canvas on screen, opaque pixels in the picture itself.
internal sealed class MosaicStroke : Stroke
{
    private const int Block = 16; // at least this many physical pixels along each side
    private readonly Rect box;
    private readonly int columns, rows;
    private readonly uint[] colors;

    public Image Preview { get; }
    public int Order { get; }

    public MosaicStroke(Rect region, BitmapSource? desktop, Point offset, double scale, int order)
        : base(new StylusPointCollection(new[] { new Point(region.X + region.Width / 2, region.Y + region.Height / 2) }),
            new DrawingAttributes { StylusTip = StylusTip.Rectangle, Width = region.Width, Height = region.Height, IgnorePressure = true })
    {
        box = region;
        Order = order;
        int x = Down(region.Left * scale), y = Down(region.Top * scale);
        int w = Up(region.Right * scale) - x, h = Up(region.Bottom * scale) - y;
        // Divide the remainder among the blocks. A final sliver must never become a sample
        // of a single pixel. A mark too small for even one block is solid instead.
        int side = Math.Max(Block, (int)Math.Round(Block * scale));
        columns = Math.Max(1, w / side);
        rows = Math.Max(1, h / side);
        colors = new uint[columns * rows];
        int left = x + (int)offset.X, top = y + (int)offset.Y;
        if (desktop is null || w < Block || h < Block || left < 0 || top < 0 || left + w > desktop.PixelWidth || top + h > desktop.PixelHeight)
        {
            var c = DrawTheme.Chosen.Color;
            Array.Fill(colors, 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | c.B);
        }
        else Average(desktop, left, top, w, h);

        var tiles = BitmapSource.Create(columns, rows, 96, 96, PixelFormats.Pbgra32, null, colors, columns * 4);
        tiles.Freeze();
        Preview = new Image { Source = tiles, Width = region.Width, Height = region.Height, Stretch = Stretch.Fill, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(Preview, BitmapScalingMode.NearestNeighbor);
        InkCanvas.SetLeft(Preview, region.X);
        InkCanvas.SetTop(Preview, region.Y);
    }

    protected override void DrawCore(DrawingContext drawingContext, DrawingAttributes drawingAttributes)
    {
        // Only the hit target lives in the ink layer.
    }

    // Read a single row of blocks at a time, never another whole screen. Keep only the means.
    private void Average(BitmapSource desktop, int left, int top, int w, int h)
    {
        var band = new byte[w * ((h + rows - 1) / rows) * 4];
        for (int row = 0; row < rows; row++)
        {
            int y = row * h / rows, height = (row + 1) * h / rows - y;
            desktop.CopyPixels(new Int32Rect(left, top + y, w, height), band, w * 4, 0);
            for (int col = 0; col < columns; col++)
            {
                int x = col * w / columns, end = (col + 1) * w / columns;
                uint b = 0, g = 0, r = 0;
                for (int line = 0; line < height; line++)
                    for (int i = (line * w + x) * 4, stop = (line * w + end) * 4; i < stop; i += 4)
                    {
                        b += band[i];
                        g += band[i + 1];
                        r += band[i + 2];
                    }
                uint n = (uint)((end - x) * height);
                colors[row * columns + col] = 0xFF000000u | (r / n << 16) | (g / n << 8) | (b / n);
            }
        }
    }

    // Round outwards, allowing for a whole pixel divided by the monitor scale and multiplied back.
    private static int Down(double value) => (int)Math.Floor(Math.Round(value, 6));
    private static int Up(double value) => (int)Math.Ceiling(Math.Round(value, 6));

    /// Stamp rather than blend: even the edge pixels lose their original colour and alpha.
    public void Cover(byte[] bgra, int width, int height, Rect area)
    {
        double sx = width / area.Width, sy = height / area.Height;
        int x = Down((box.Left - area.Left) * sx), y = Down((box.Top - area.Top) * sy);
        int w = Up((box.Right - area.Left) * sx) - x, h = Up((box.Bottom - area.Top) * sy) - y;
        var pixels = MemoryMarshal.Cast<byte, uint>(bgra.AsSpan());
        for (int row = 0; row < rows; row++)
        {
            int top = Math.Max(0, y + row * h / rows), bottom = Math.Min(height, y + (row + 1) * h / rows);
            for (int col = 0; col < columns; col++)
            {
                int left = Math.Max(0, x + col * w / columns), right = Math.Min(width, x + (col + 1) * w / columns);
                if (right <= left) continue;
                for (int line = top; line < bottom; line++)
                    pixels.Slice(line * width + left, right - left).Fill(colors[row * columns + col]);
            }
        }
    }
}
