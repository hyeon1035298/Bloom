using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// Lines of UTF-8 text from a stream, read in chunks: a line longer than `maxLine` bytes, or a stream longer than
/// `maxTotal` bytes (0: no bound), ends with ResponseTooLargeException before it is held whole. A line ends at \n (a
/// \r before it goes too); a last line with no end is still a line.
internal sealed class BoundedLineReader
{
    private readonly Stream stream;
    private readonly int maxLine;
    private readonly long maxTotal;
    private readonly byte[] buffer = new byte[16 * 1024];
    private MemoryStream? line; // a line that runs past the buffer's end, gathered (made the first time one does)
    private int start, end;
    private long total;
    private bool first = true;

    public BoundedLineReader(Stream stream, int maxLine, long maxTotal = 0)
    {
        this.stream = stream;
        this.maxLine = maxLine;
        this.maxTotal = maxTotal;
    }

    /// The next line, null at the end of the stream.
    public string? ReadLine()
    {
        while (true)
        {
            if (Take(out string? text)) return text;
            int n = stream.Read(buffer, 0, buffer.Length);
            if (Filled(n, out text)) return text;
        }
    }

    public async ValueTask<string?> ReadLineAsync(CancellationToken ct)
    {
        while (true)
        {
            if (Take(out string? text)) return text;
            int n = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (Filled(n, out text)) return text;
        }
    }

    /// Takes from the buffer up to a line end; false when it holds none.
    private bool Take(out string? text)
    {
        text = null;
        if (start == end) return false;
        int at = Array.IndexOf(buffer, (byte)'\n', start, end - start);
        int count = at < 0 ? end - start : at - start;
        long held = line?.Length ?? 0;
        if (held + count > maxLine) throw new ResponseTooLargeException();
        if (at >= 0 && held == 0)
        {
            // the whole line is in the buffer: read where it is, not copied out first
            text = Text(buffer.AsSpan(start, count));
            start = at + 1;
            return true;
        }
        (line ??= new()).Write(buffer, start, count);
        if (at < 0)
        {
            start = end;
            return false;
        }
        start = at + 1;
        text = Flush();
        return true;
    }

    /// n bytes came (0: the stream ended); true with the last line (or null) when it ended.
    private bool Filled(int n, out string? text)
    {
        text = null;
        if (n == 0)
        {
            text = line is { Length: > 0 } ? Flush() : null;
            return true;
        }
        total += n;
        if (maxTotal > 0 && total > maxTotal) throw new ResponseTooLargeException();
        start = 0;
        end = n;
        return false;
    }

    private string Flush()
    {
        string text = Text(line!.GetBuffer().AsSpan(0, (int)line.Length));
        line.SetLength(0);
        return text;
    }

    /// A line's bytes as text: a \r at its end dropped, and a byte-order mark at the start of the stream.
    private string Text(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > 0 && bytes[^1] == '\r') bytes = bytes[..^1];
        string text = Encoding.UTF8.GetString(bytes);
        if (!first) return text;
        first = false;
        return text.TrimStart('\uFEFF'); // a byte-order mark at the start of the stream
    }
}
