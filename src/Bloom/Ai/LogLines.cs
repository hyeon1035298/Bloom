using System;
using System.IO;
using Bloom.Core;

namespace Bloom.Ai;

/// Reads the whole lines of a log file from an offset as bytes, no string made of any: a line ends at '\n', and the
/// unfinished line at the end is left for the next read (the offset returned stops before it). One buffer serves a
/// whole pass and goes with it; it grows to the longest line up to Max (or the one given), and a longer line is
/// skipped (and logged).
/// The file is opened so that its CLI may go on writing, renaming or deleting it.
internal sealed class LogLines
{
    public const int First = 1 << 20, Max = 64 << 20;
    // Read large histories in half-MiB blocks. A small append still uses the initial buffer.
    private const int TokenBuffer = 512 << 10;
    private const int TokenTail = 64 << 10; // well beyond a title line
    private static int Overlap => "\"token_usage_record\""u8.Length - 1; // the longest marker, split between reads

    private readonly int max;
    private byte[] buffer;

    /// `max`: the longest line kept (the tests give a small one).
    public LogLines(int max = Max, int first = First)
    {
        this.max = max;
        buffer = new byte[Math.Clamp(first, 1, max)];
    }

    /// What to do with one line (without its '\n') that starts `at` bytes into the file.
    public delegate void Line(ReadOnlySpan<byte> line, long at);

    /// Bytes read from disk by this reader so far.
    public long Bytes { get; private set; }

    /// Reads `path` from `offset` to its last '\n' → the offset just past that '\n' (`offset` itself when there is none).
    /// Throws IOException or UnauthorizedAccessException when the file can't be read.
    public long Read(string path, long offset, Line each) => ReadMemory(path, offset, (line, at) => each(line.Span, at));

    /// Only the token scan can reject a long line by its bytes. Pictures can stretch an otherwise
    /// uninteresting line to many MiB; don't keep that much room for the rest of the pass.
    public long ReadTokens(string path, long offset, TokenSource source, Line each) =>
        ReadMemory(path, offset, (line, at) => each(line.Span, at), null, source);

    /// A JSON reader can borrow the bytes directly until its callback returns. Stop at the size seen
    /// at open (or in the listing): a busy writer must not keep the other files waiting for EOF.
    public long ReadMemory(string path, long offset, Action<ReadOnlyMemory<byte>, long> each, long? length = null) =>
        ReadMemory(path, offset, each, length, null);

    private long ReadMemory(string path, long offset, Action<ReadOnlyMemory<byte>, long> each, long? length, TokenSource? source)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        if (offset > 0) file.Position = offset;
        long left = (length ?? file.Length) - offset;
        long at = offset; // where buffer[0] lies in the file
        int limit = source is null ? max : Math.Min(TokenBuffer, max);
        if (source is not null && left >= limit && buffer.Length < limit)
            buffer = GC.AllocateUninitializedArray<byte>(limit);
        long split = -1; // start of the line whose first bytes are no longer in the buffer
        bool candidate = false, skipped = false;
        int filled = 0;
        while (left > 0)
        {
            if (filled == buffer.Length)
            {
                if (buffer.Length < limit) Array.Resize(ref buffer, Math.Min(buffer.Length * 2, limit));
                else
                {
                    if (split < 0) split = at;
                    if (!skipped && at + filled - split >= max)
                    {
                        skipped = true;
                        TooLong(path, split);
                    }
                    if (!skipped && !candidate) candidate = MayCount(source, buffer, split);
                    int keep = skipped || candidate ? 0 : Overlap;
                    if (keep > 0) buffer.AsSpan(filled - keep).CopyTo(buffer);
                    at += filled - keep;
                    filled = keep;
                }
            }
            int n = file.Read(buffer, filled, (int)Math.Min(left, buffer.Length - filled));
            if (n == 0) break;
            left -= n;
            Bytes += n;
            int start = 0, from = filled;
            filled += n;
            while (true)
            {
                int end = buffer.AsSpan(from, filled - from).IndexOf((byte)'\n');
                if (end < 0) break;
                end += from;
                if (split >= 0)
                {
                    if (!skipped)
                    {
                        long size = at + end - split;
                        if (size >= max) TooLong(path, split);
                        else if (candidate || MayCount(source, buffer.AsSpan(0, end), split))
                            each(Whole(file, split, (int)size), split);
                    }
                    split = -1;
                    skipped = candidate = false;
                }
                else each(buffer.AsMemory(start, end - start), at + start);
                start = from = end + 1;
            }
            if (start > 0)
            {
                // A long, marker-free tail needn't be moved to the front or shorten the
                // next read. Keep just the overlap; a later marker still takes the Whole path.
                if (source is not null && left > 0 && filled - start >= TokenTail &&
                    !MayCount(source, buffer.AsSpan(start, filled - start), at + start))
                {
                    split = at + start;
                    start = filled - Overlap;
                }
                // An unfinished tail is read again from its file offset next pass.
                if (left > 0 && filled > start) Buffer.BlockCopy(buffer, start, buffer, 0, filled - start);
                at += start;
                filled -= start;
            }
        }
        return split >= 0 ? split : at;
    }

    private static bool MayCount(TokenSource? source, ReadOnlySpan<byte> bytes, long at) =>
        source == TokenSource.Codex ? CodexLog.MayCount(bytes, at) : ClaudeLog.MayCount(bytes);

    /// A possible call still goes through the full parser. Read just that line on the same handle;
    /// a replacement file at the same path is not the file we scanned. Don't consume a changed boundary.
    private static ReadOnlyMemory<byte> Whole(FileStream file, long at, int size)
    {
        var bytes = GC.AllocateUninitializedArray<byte>(size + 1);
        long resume = file.Position;
        file.Position = at;
        file.ReadExactly(bytes);
        file.Position = resume;
        if (bytes.AsSpan().IndexOf((byte)'\n') != size) throw new IOException("Log line changed while reading.");
        return bytes.AsMemory(0, size);
    }

    private void TooLong(string path, long at) =>
        Log.Write($"token count: a line over {(max >= 1 << 20 ? $"{max >> 20} MB" : $"{max} bytes")} skipped in {Path.GetFileName(path)} at {at}");
}
