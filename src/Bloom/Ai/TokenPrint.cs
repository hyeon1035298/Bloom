using System;

namespace Bloom.Ai;

/// What a listing of the log folders saw, without opening a file: how many entries, their bytes, the newest write, and
/// a hash of every path, size and time, the Codex name files' too (TokenScan.Look). A pass whose listing gives the print
/// of the last whole pass has nothing to read, and the index isn't loaded (TokenStats). Kept in memory only: the hash
/// is of this run.
internal record struct TokenPrint(int Entries, long Bytes, long Newest, ulong Hash)
{
    private const ulong Prime = 0x100000001B3; // FNV-1a's

    /// One more entry (`size` -1: a name file that is not there).
    public void Add(ReadOnlySpan<char> path, long size, long mtime)
    {
        Entries++;
        if (size > 0) Bytes += size;
        Newest = Math.Max(Newest, mtime);
        Hash = (Hash ^ (uint)string.GetHashCode(path, StringComparison.OrdinalIgnoreCase)) * Prime;
        Hash = (Hash ^ (ulong)size) * Prime;
        Hash = (Hash ^ (ulong)mtime) * Prime;
    }
}
