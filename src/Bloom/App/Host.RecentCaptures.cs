using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Host
{
    /// Only an explicit action reads full pixels. A copy from history must not make another saved capture.
    internal async Task UseCapture(RecentCapture entry, string kind, Func<bool> current)
    {
        if (kind == "copy")
        {
            var (dib, png) = await Task.Run(() => CopyData(entry));
            if (!current()) return;
            if (Launch.CopyPicture(dib, png)) Window.Dismiss();
            else Window.ShowToast(Launch.Copied(false, ""));
            return;
        }
        var shot = await Task.Run(() => ReadCapture(entry, kind));
        if (!current()) return;
        var placed = shot with { Rect = Launcher.CapturePlace(shot.Rect.Width, shot.Rect.Height) };
        if (kind == "draw") DrawOn(placed);
        else await LensDo(kind, placed);
    }

    private static BitmapFrame CaptureFrame(Stream file)
    {
        // Launch.Dib asks for the rows bottom first. Let WIC cache decoded rows rather than start the PNG again.
        var decoder = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > Ocr.OcrReaderProtocol.MaxPixels) throw new InvalidDataException("capture too large");
        return frame;
    }

    internal static (byte[] Dib, byte[] Png) CopyData(RecentCapture entry)
    {
        using var file = entry.Open();
        var frame = CaptureFrame(file);
        var dib = Launch.Dib(frame);
        if (frame.Decoder is not PngBitmapDecoder || file.Length > dib.Length) return (dib, Encode(frame));
        file.Position = 0;
        var png = new byte[file.Length];
        file.ReadExactly(png);
        return (dib, png);
    }

    internal static LensShot ReadCapture(RecentCapture entry, string kind)
    {
        using var file = entry.Open();
        var frame = CaptureFrame(file);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        var rect = new Ocr.ScreenRect(0, 0, w, h);
        var at = entry.WrittenUtc.ToLocalTime();
        // A draft can stay open while the original is replaced. Keep the verified bytes (including
        // animated frames) with pasted attachments; convert only a format the chat cannot read.
        if (kind == "ask")
        {
            if (Ai.Chats.ImageType(entry.File) is null) return new LensShot(rect, [], ChatAttach.FromPicture(frame), at);
            string path = Paths.InLocal(Path.Combine("ai", "paste", Guid.NewGuid().ToString("N"), Path.GetFileName(entry.File)));
            file.Position = 0;
            AtomicFile.Write(path, output => file.CopyTo(output), overwrite: false);
            return new LensShot(rect, [], path, at);
        }
        var pixels = new byte[w * h * 4];
        var format = kind == "pin" ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
        new FormatConvertedBitmap(frame, format, null, 0).CopyPixels(pixels, w * 4, 0);
        // A pin keeps the pixels it opened. Its save must not copy a JPEG as a PNG, or a different file now at this path.
        return new LensShot(rect, pixels, "", at);
    }
}
