using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Bloom.Ai;

/// The two large tables of an index. The sorted (key, hour) pairs stay on disk. A file's id and path
/// are UTF-16 in the mapping (the same string once for a Claude log). Hash the id for this process only
/// and compare its actual characters, even on a hash collision. One dictionary of offsets and listing
/// numbers replaces the names, paths and file objects of the files which haven't changed.
internal sealed class TokenCatalog : IEqualityComparer<int>, IAlternateEqualityComparer<ReadOnlySpan<char>, int>
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal readonly record struct Entry(ulong Key, int Hour);

    private readonly int keysAt, keyBytes;
    private readonly Dictionary<int, int> rows;
    private int listing;

    internal TokenImage Image { get; set; }
    public int Count => rows.Count;
    public ReadOnlySpan<Entry> Keys => MemoryMarshal.Cast<byte, Entry>(Image.Bytes.Slice(keysAt, keyBytes));

    public TokenCatalog(TokenImage image, BinaryReader reader)
    {
        Image = image;
        int keys = reader.ReadInt32();
        keysAt = (int)image.Stream.Position;
        keyBytes = checked(keys * 12);
        int at = checked(keysAt + keyBytes);
        int files = Number(at);
        at += 4;
        if (keys < 0 || files < 0 || files > (image.Bytes.Length - at) / 37) throw new InvalidDataException("token catalog size");
        rows = new Dictionary<int, int>(files, this);
        for (int i = 0; i < files; i++)
        {
            int length = Number(at);
            if (length < 33 || length > image.Bytes.Length - at - 4) throw new InvalidDataException("token file size");
            rows.Add(at, 0);
            at += 4 + length;
        }
        if (at != image.Bytes.Length - System.Security.Cryptography.SHA256.HashSizeInBytes) throw new InvalidDataException("token catalog end");
    }

    public bool Seen(ulong key, int keepFrom) => Seen(Keys, key, keepFrom);

    internal static bool Seen(ReadOnlySpan<Entry> keys, ulong key, int keepFrom)
    {
        int lo = 0, hi = keys.Length - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (key < keys[mid].Key) hi = mid - 1;
            else if (key > keys[mid].Key) lo = mid + 1;
            else return keys[mid].Hour >= keepFrom;
        }
        return false;
    }

    public int CountKeys(int keepFrom) => CountKeys(Keys, keepFrom);

    internal static int CountKeys(ReadOnlySpan<Entry> keys, int keepFrom)
    {
        int n = 0;
        foreach (var entry in keys)
            if (entry.Hour >= keepFrom) n++;
        return n;
    }

    public void BeginListing() => listing++;

    /// Only the unchanged file itself may be skipped. A second path of the same rollout must compete
    /// with it on plain vs compressed and write time, whichever one the listing met first.
    public bool Same(ReadOnlySpan<char> id, ReadOnlySpan<char> path, long size, long time)
    {
        var lookup = rows.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!lookup.TryGetValue(id, out int row, out _)) return false;
        var saved = Path(row, out int data);
        var stamp = Image.Bytes[data..];
        if (BinaryPrimitives.ReadInt64LittleEndian(stamp) != size || BinaryPrimitives.ReadInt64LittleEndian(stamp[8..]) != time
            || !path.Equals(saved, StringComparison.OrdinalIgnoreCase)) return false;
        rows[row] = listing;
        return true;
    }

    /// Move the row to the small writable part of the index, or forget it altogether (a log gone).
    public bool Take(ReadOnlySpan<char> id, out int row, out bool listed)
    {
        bool found = rows.GetAlternateLookup<ReadOnlySpan<char>>().Remove(id, out row, out int when);
        listed = found && when == listing;
        return found;
    }

    public string Open(int row)
    {
        string path = Path(row, out int data).ToString();
        Image.Stream.Position = data;
        return path;
    }

    public List<string> Missing(List<string> roots)
    {
        var gone = new List<string>();
        foreach (var (row, when) in rows)
        {
            if (when == listing) continue;
            var path = Path(row, out _);
            foreach (string root in roots)
                if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    gone.Add(Id(row).ToString());
                    break;
                }
        }
        return gone;
    }

    public void CopyRows(BinaryWriter writer)
    {
        foreach (int row in rows.Keys) writer.Write(Image.Bytes.Slice(row, Number(row) + 4));
    }

    private int Number(int at) => BinaryPrimitives.ReadInt32LittleEndian(Image.Bytes[at..]);
    private ReadOnlySpan<char> Text(int at) => MemoryMarshal.Cast<byte, char>(Image.Bytes.Slice(at + 4, Number(at)));
    private ReadOnlySpan<char> Id(int row) => Text(row + 4);
    private ReadOnlySpan<char> Path(int row, out int data)
    {
        int at = row + 8 + Number(row + 4);
        data = at + 4 + Number(at);
        return Number(at) == 0 ? Id(row) : Text(at);
    }

    public bool Equals(int a, int b) => a == b || Equals(Id(a), b);
    public bool Equals(ReadOnlySpan<char> id, int row) => id.Equals(Id(row), StringComparison.OrdinalIgnoreCase);
    public int GetHashCode(int row) => GetHashCode(Id(row));
    public int GetHashCode(ReadOnlySpan<char> id) => string.GetHashCode(id, StringComparison.OrdinalIgnoreCase);

    // Only rows already present in the mapping have offsets. Additions go to TokenIndex.Files.
    public int Create(ReadOnlySpan<char> id) => throw new NotSupportedException();
}
