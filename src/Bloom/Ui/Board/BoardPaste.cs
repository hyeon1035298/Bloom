using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// What the clipboard holds that the board can take: a picture, files or text (in that order when it holds more than
/// one). Read on the UI thread; a picture is written into the board's assets off it.
internal static class BoardPaste
{
    /// The clipboard format browsers and the Snipping Tool put a picture in as PNG bytes (it keeps transparency).
    private const string PngFormat = "PNG";

    /// True when the clipboard holds a picture, files or text. Another app holding the clipboard reads as nothing.
    public static bool CanPaste()
    {
        try
        {
            return Clipboard.ContainsData(PngFormat) || Clipboard.ContainsImage() || Clipboard.ContainsFileDropList() || Clipboard.ContainsText();
        }
        catch (ExternalException e)
        {
            Log.Error("board paste", e);
            return false;
        }
    }

    /// The clipboard's content; null when it holds nothing the board can take or cannot be read now.
    public static Content? Read()
    {
        try
        {
            if (ReadPicture() is { } picture) return new Content(picture, null, null);
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().Where(p => !string.IsNullOrEmpty(p)).ToList();
                if (files.Count > 0) return new Content(null, files, null);
            }
            if (Clipboard.ContainsText() && Clipboard.GetText() is { Length: > 0 } text) return new Content(null, null, text);
        }
        catch (Exception e) when (e is ExternalException or IOException or NotSupportedException or ArgumentException or FormatException)
        {
            Log.Error("board paste", e);
        }
        return null;
    }

    /// The "PNG" format's bytes as they are when they hold a picture; else the copied bitmap, frozen so the work can
    /// encode it (a copy only when it can't be frozen).
    private static Picture? ReadPicture()
    {
        if (Clipboard.ContainsData(PngFormat) && Clipboard.GetData(PngFormat) is MemoryStream png)
        {
            byte[] bytes = png.ToArray();
            if (BoardWebImageFetcher.SniffImageExtension(bytes) is { } sniffed) return new Picture(bytes, sniffed, null);
        }
        if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } bitmap)
        {
            if ((long)bitmap.PixelWidth * bitmap.PixelHeight > BoardWebImageFetcher.MaxImagePixels) return null;
            BitmapSource frozen = bitmap.CanFreeze ? bitmap : new WriteableBitmap(bitmap);
            frozen.Freeze();
            return new Picture(null, ".png", frozen);
        }
        return null;
    }

    /// The picture written into the board's assets (encoded as PNG first when it is a bitmap) and its image card's
    /// fields. Runs off the UI thread; throws BoardFileTooLargeException past the embed limit.
    public static BoardImage Store(string boardDir, Picture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        byte[] bytes = picture.Bytes ?? EncodePng(picture.Bitmap!);
        if (bytes.LongLength > BoardAssets.EmbedHardMaxBytes) throw new BoardFileTooLargeException(bytes.LongLength, BoardAssets.EmbedHardMaxBytes);
        string extension = BoardAssets.NormalizeExtension(picture.Extension);
        string sha = BoardAssets.WriteIn(boardDir, bytes, extension);
        BoardWebImageFetcher.TryReadSafeDimensions(bytes, picture.Extension, out int w, out int h);
        return new BoardImage
        {
            AssetHash = sha,
            Extension = extension,
            OriginalWidth = w,
            OriginalHeight = h,
            PaletteHex = BoardImagePalette.Of(BoardAssets.AssetPath(boardDir, sha, extension)),
        };
    }

    private static byte[] EncodePng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// A copied picture: encoded bytes (`Extension` as sniffed, with its dot) or a frozen bitmap still to encode.
    internal sealed record Picture(byte[]? Bytes, string Extension, BitmapSource? Bitmap);

    /// One of: a picture, the copied files' paths, or text.
    internal sealed record Content(Picture? Picture, IReadOnlyList<string>? Files, string? Text);
}
