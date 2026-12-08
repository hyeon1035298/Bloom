using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Bloom.Ocr;

/// What Bloom and its OCR reader process (OcrReader) say over the child's stdin and stdout, binary and little-endian:
///   request  int32 width, int32 height, string language tag, byte automatic (1: the tag is the 자동 choice and the
///            text may pick other models), width * height * 4 bytes BGRA
///   reply    byte 0 + string OcrOutput as JSON, or byte 1 + string error ("<type>: <message>")
/// A string is an int32 byte count and that many bytes of UTF-8. Anything else is malformed (InvalidDataException).
internal static class OcrReaderProtocol
{
    /// The largest picture a request carries (pixels): two 4K screens side by side, with room.
    public const int MaxPixels = 8192 * 4096;

    /// The longest string either side sends (bytes): a full screen of text is a few hundred KB of JSON.
    public const int MaxString = 16 * 1024 * 1024;

    private const byte Ok = 0, Failed = 1;

    public static void WriteRequest(Stream s, string language, int width, int height, byte[] bgra, bool automatic = false)
    {
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels) throw new ArgumentOutOfRangeException(nameof(width), $"{width} x {height}");
        if (bgra.Length < width * height * 4) throw new ArgumentException("fewer pixels than width x height", nameof(bgra));
        var w = new BinaryWriter(s, Encoding.UTF8, leaveOpen: true);
        w.Write(width);
        w.Write(height);
        WriteString(w, language);
        w.Write(automatic);
        w.Write(bgra, 0, width * height * 4);
        w.Flush();
    }

    /// The next request, or null when the stream ended before one began (Bloom closed it).
    public static (string language, int width, int height, byte[] bgra, bool automatic)? ReadRequest(Stream s)
    {
        var r = new BinaryReader(s, Encoding.UTF8, leaveOpen: true);
        int width;
        try
        {
            width = r.ReadInt32();
        }
        catch (EndOfStreamException)
        {
            return null;
        }
        int height = r.ReadInt32();
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels) throw new InvalidDataException($"picture {width} x {height}");
        string language = ReadString(r);
        byte flag = r.ReadByte();
        if (flag > 1) throw new InvalidDataException($"automatic {flag}");
        byte[] bgra = ReadExactly(r, width * height * 4);
        return (language, width, height, bgra, flag == 1);
    }

    public static void WriteReply(Stream s, OcrOutput output) => Reply(s, Ok, JsonSerializer.Serialize(output));

    public static void WriteError(Stream s, string error) => Reply(s, Failed, error);

    /// The reply's reading; an error reply throws OcrReaderException with its text.
    public static OcrOutput ReadReply(Stream s)
    {
        var r = new BinaryReader(s, Encoding.UTF8, leaveOpen: true);
        byte status = r.ReadByte();
        if (status is not (Ok or Failed)) throw new InvalidDataException($"reply status {status}");
        string body = ReadString(r);
        if (status == Failed) throw new OcrReaderException(body);
        try
        {
            return JsonSerializer.Deserialize<OcrOutput>(body) is { Text: not null, Lines: not null, Language: not null } o ? o : throw new InvalidDataException("reply without a reading");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("reply is not a reading: " + e.Message, e);
        }
    }

    private static void Reply(Stream s, byte status, string body)
    {
        var w = new BinaryWriter(s, Encoding.UTF8, leaveOpen: true);
        w.Write(status);
        WriteString(w, body);
        w.Flush();
    }

    private static void WriteString(BinaryWriter w, string text)
    {
        byte[] b = Encoding.UTF8.GetBytes(text);
        if (b.Length > MaxString) throw new ArgumentException("string too long", nameof(text));
        w.Write(b.Length);
        w.Write(b);
    }

    private static string ReadString(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n < 0 || n > MaxString) throw new InvalidDataException($"string of {n} bytes");
        return Encoding.UTF8.GetString(ReadExactly(r, n));
    }

    private static byte[] ReadExactly(BinaryReader r, int n)
    {
        byte[] b = r.ReadBytes(n);
        return b.Length == n ? b : throw new EndOfStreamException($"{b.Length} of {n} bytes");
    }
}
