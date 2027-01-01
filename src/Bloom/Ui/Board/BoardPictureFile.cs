using System;
using System.IO;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Ui.Board;

/// A picture file on its way into a board. Off the UI thread: the file may be large.
internal static class BoardPictureFile
{
    /// The start of a file, which says what it is and how large its picture is.
    private const int HeadBytes = 1 << 20;

    /// The picture at `path` copied into the board's assets and what a card keeps of it; null when it is no picture the
    /// board can show (PNG, JPEG, GIF, WebP) or too large to be kept in it.
    public static BoardImage? CopyIn(string boardDir, string path)
    {
        long length = new FileInfo(path).Length;
        if (length > BoardAssets.EmbedHardMaxBytes) return null;
        byte[] head = ReadHead(path, (int)Math.Min(length, HeadBytes));
        if (BoardWebImageFetcher.SniffImageExtension(head) is not { } sniffed) return null;
        string extension = BoardAssets.NormalizeExtension(sniffed);
        string sha = BoardAssets.CopyIn(boardDir, path, extension, out _);
        BoardWebImageFetcher.TryReadSafeDimensions(head, sniffed, out int w, out int h);
        return new BoardImage { AssetHash = sha, Extension = extension, OriginalWidth = w, OriginalHeight = h };
    }

    private static byte[] ReadHead(string path, int count)
    {
        var head = new byte[count];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        stream.ReadExactly(head);
        return head;
    }
}
