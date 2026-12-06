using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Lab;

/// What is measured on the reference picture on this PC before the AI sees it: its size and the palette with each
/// colour's share (Core\PaletteExtract, no AI, the same picture gives the same palette).
internal sealed record ReferenceMeasure(int Width, int Height, IReadOnlyList<PaletteShare> Palette)
{
    /// Colours kept: more than this and a model blends them all.
    public const int PaletteCount = 6;

    /// Reads the picture a row at a time (only the rows the palette looks at are kept, so a big picture is never in memory
    /// whole); null when it is gone or does not decode.
    public static ReferenceMeasure? Read(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            using var fs = File.OpenRead(file);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None).Frames[0];
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var points = PaletteExtract.Sample(w, h, (y, row) => bgra.CopyPixels(new System.Windows.Int32Rect(0, y, w, 1), row, w * 4, 0));
            var colors = PaletteExtract.Of(points, PaletteCount).Select(c => new PaletteShare(ColorBook.Hex(c.Color), Math.Round(c.Share, 4))).ToList();
            return new ReferenceMeasure(w, h, colors);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException)
        {
            Log.Error("image prompt measure", e);
            return null;
        }
    }
}
