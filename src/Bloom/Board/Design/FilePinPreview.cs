using System;
using System.Buffers.Binary;
using System.IO;

namespace Bloom.Board.Design;

/// Preview category for a file pin card on the board.
internal enum PinPreviewCategory
{
    Image,
    Pdf,
    Psd,
    Font,
    Video,
    Audio,
    Archive,
    Markdown,
    Other,
}

/// Pure C# file-pin preview helpers: safe Adobe PSD/PSB embedded JPEG thumbnail extraction (Image Resource ID 1036)
/// and extension classification for card preview routing.
internal static class FilePinPreview
{
    private const int PsdHeaderSize = 26;
    private const ushort PsdVersionStandard = 1;
    private const ushort PsdVersionLarge = 2;
    private const ushort ResourceIdThumbnail5 = 1036;
    private const int ThumbnailHeaderSize = 28;
    private const uint ThumbnailFormatJpeg = 1;
    private const int MinBlockBytes = 12;
    private const int MaxResourceBlocks = 4096;
    private const long MaxSectionSkipBytes = 256L * 1024 * 1024;
    private const long MaxResourcesSectionBytes = 128L * 1024 * 1024;
    private const int MaxThumbnailBytes = 16 * 1024 * 1024;

    /// Extracts the embedded Photoshop 5.0+ JPEG thumbnail (8BIM Resource ID 1036) from a PSD/PSB stream.
    /// Returns null safely on missing thumbnails or malformed/truncated streams without overflowing or hanging.
    public static byte[]? ExtractPsdThumbnailJpeg(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> header = stackalloc byte[PsdHeaderSize];
        if (!TryReadExact(stream, header)) return null;
        if (header[0] != (byte)'8' || header[1] != (byte)'B' || header[2] != (byte)'P' || header[3] != (byte)'S') return null;

        ushort version = BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4, 2));
        if (version != PsdVersionStandard && version != PsdVersionLarge) return null;

        // Color Mode Data section: uint32 length + payload.
        if (!TryReadUInt32Be(stream, out uint colorModeLength)) return null;
        if (!TrySkip(stream, colorModeLength)) return null;

        // Image Resources section: uint32 length + sequence of 8BIM blocks.
        if (!TryReadUInt32Be(stream, out uint resourcesLength)) return null;
        if (resourcesLength < MinBlockBytes || resourcesLength > MaxResourcesSectionBytes) return null;
        if (stream.CanSeek && resourcesLength > stream.Length - stream.Position) return null;

        long remaining = resourcesLength;
        Span<byte> prefix = stackalloc byte[7]; // "8BIM" (4) + resourceId (2) + pascal name length (1)
        Span<byte> thumbHeader = stackalloc byte[ThumbnailHeaderSize];

        int blocks = 0;
        while (remaining >= MinBlockBytes && blocks++ < MaxResourceBlocks)
        {
            if (!TryReadExact(stream, prefix)) return null;
            if (prefix[0] != (byte)'8' || prefix[1] != (byte)'B' || prefix[2] != (byte)'I' || prefix[3] != (byte)'M') return null;

            ushort resourceId = BinaryPrimitives.ReadUInt16BigEndian(prefix.Slice(4, 2));
            byte nameLen = prefix[6];
            // Pascal string (1 + nameLen bytes) padded to an even total byte count.
            int nameTail = nameLen + ((nameLen & 1) == 0 ? 1 : 0);
            long blockHeaderBytes = 7L + nameTail + 4L;
            if (blockHeaderBytes > remaining) return null;

            if (!TrySkip(stream, nameTail)) return null;
            if (!TryReadUInt32Be(stream, out uint dataSize)) return null;
            remaining -= blockHeaderBytes;

            if (dataSize > remaining) return null;

            if (resourceId == ResourceIdThumbnail5)
            {
                if (dataSize <= ThumbnailHeaderSize) return null;
                if (!TryReadExact(stream, thumbHeader)) return null;

                uint format = BinaryPrimitives.ReadUInt32BigEndian(thumbHeader.Slice(0, 4));
                if (format != ThumbnailFormatJpeg) return null;

                uint compressedSize = BinaryPrimitives.ReadUInt32BigEndian(thumbHeader.Slice(20, 4));
                long availableJpeg = (long)dataSize - ThumbnailHeaderSize;
                long jpegLen = compressedSize > 0 && compressedSize <= availableJpeg ? compressedSize : availableJpeg;
                if (jpegLen < 4 || jpegLen > MaxThumbnailBytes) return null;

                var jpeg = new byte[(int)jpegLen];
                if (!TryReadExact(stream, jpeg)) return null;
                if (jpeg[0] != 0xFF || jpeg[1] != 0xD8) return null;
                return jpeg;
            }

            long paddedSize = (long)dataSize + ((dataSize & 1) != 0 ? 1L : 0L);
            long toSkip = paddedSize <= remaining ? paddedSize : dataSize;
            if (!TrySkip(stream, toSkip)) return null;
            remaining -= toSkip;
        }

        return null;
    }

    /// Maps a file extension (with or without leading dot, or full file name) to its pin preview category.
    public static PinPreviewCategory ClassifyExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return PinPreviewCategory.Other;
        ReadOnlySpan<char> span = ext.AsSpan().Trim();
        int lastDot = span.LastIndexOf('.');
        if (lastDot >= 0) span = span[(lastDot + 1)..];
        if (span.IsEmpty) return PinPreviewCategory.Other;

        return span.ToString().ToUpperInvariant() switch
        {
            "PNG" or "JPG" or "JPEG" or "WEBP" or "BMP" or "GIF" or "TIF" or "TIFF" or "ICO" or "SVG" or "AVIF" or "HEIC" or "HEIF" or "JXL" or "TGA" => PinPreviewCategory.Image,
            "PDF" => PinPreviewCategory.Pdf,
            "PSD" or "PSB" => PinPreviewCategory.Psd,
            "TTF" or "OTF" or "WOFF" or "WOFF2" or "TTC" => PinPreviewCategory.Font,
            "MP4" or "MOV" or "MKV" or "WEBM" or "AVI" or "WMV" or "M4V" or "FLV" => PinPreviewCategory.Video,
            "MP3" or "WAV" or "FLAC" or "OGG" or "M4A" or "AAC" or "OPUS" or "WMA" => PinPreviewCategory.Audio,
            "ZIP" or "7Z" or "RAR" or "TAR" or "GZ" or "TGZ" or "BZ2" or "XZ" or "BLOOMBOARD" => PinPreviewCategory.Archive,
            "MD" or "MARKDOWN" or "MDX" => PinPreviewCategory.Markdown,
            _ => PinPreviewCategory.Other,
        };
    }

    private static bool TryReadUInt32Be(Stream stream, out uint value)
    {
        Span<byte> buf = stackalloc byte[4];
        if (!TryReadExact(stream, buf))
        {
            value = 0;
            return false;
        }
        value = BinaryPrimitives.ReadUInt32BigEndian(buf);
        return true;
    }

    private static bool TryReadExact(Stream stream, Span<byte> buffer)
    {
        int readTotal = 0;
        while (readTotal < buffer.Length)
        {
            int n = stream.Read(buffer[readTotal..]);
            if (n <= 0) return false;
            readTotal += n;
        }
        return true;
    }

    private static bool TrySkip(Stream stream, long count)
    {
        if (count == 0) return true;
        if (count < 0 || count > MaxSectionSkipBytes) return false;

        if (stream.CanSeek)
        {
            long available = stream.Length - stream.Position;
            if (count > available) return false;
            stream.Seek(count, SeekOrigin.Current);
            return true;
        }

        Span<byte> scratch = stackalloc byte[1024];
        long left = count;
        while (left > 0)
        {
            int chunk = (int)Math.Min(left, scratch.Length);
            int n = stream.Read(scratch[..chunk]);
            if (n <= 0) return false;
            left -= n;
        }
        return true;
    }
}
