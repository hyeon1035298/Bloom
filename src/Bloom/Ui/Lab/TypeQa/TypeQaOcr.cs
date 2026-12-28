using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Ui;

/// Windows' own OCR over a glyph picture, for the text answer to start from.
internal static class TypeQaOcr
{
    /// What the picture says, one line per text line; null when nothing was read.
    public static async Task<string?> Read(string file)
    {
        if (await Task.Run(() => Bgra(file)) is not { } p) return null;
        var read = await Bloom.Ocr.WinOcr.Recognize(p.px, p.w, p.h, null);
        if (read is null) return null;
        string lines = string.Join("\n", read.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        return lines.Length > 0 ? lines : null;
    }

    private static (byte[] px, int w, int h)? Bgra(string file)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            int w = frame.PixelWidth, h = frame.PixelHeight;
            var px = new byte[w * h * 4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(px, w * 4, 0);
            return (px, w, h);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException)
        {
            Log.Error("type-qa ocr", e);
            return null;
        }
    }
}
