using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Bloom.Core;

namespace Bloom.Ai;

/// One writer, on the counting thread. A sealed base and a sequence of checksummed commits beside it.
/// A commit includes the file positions, deduplication keys and counts of the same instant. The base's
/// serial makes replay safe if replacement succeeded but clearing the old journal didn't. The old single
/// file is only a migration input: it may be the only remaining record of logs since deleted.
internal sealed class TokenStore : IDisposable
{
    private const int FoldAt = 2 << 20;
    private const int Seal = SHA256.HashSizeInBytes;
    private static ReadOnlySpan<byte> Magic => "BTK4"u8;
    private readonly string path;
    private readonly FileStream journal;
    private MemoryStream? pending;
    private TokenImage? image;
    private Guid identity;
    private long serial, committed;
    private DateTime baseTime, journalTime;
    private bool closed;
    private static (string File, DateTime Time)? kept;

    public TokenIndex Index { get; private set; } = null!;
    public bool CanReuse => committed < FoldAt;
    internal static string BasePath(string legacy) => Path.ChangeExtension(legacy, "v4.bin");
    internal static string JournalPath(string legacy) => Path.ChangeExtension(legacy, "v4.log");
    internal static string ClearPath(string legacy) => Path.ChangeExtension(legacy, "v4.clear");

    private TokenStore(string legacy)
    {
        path = BasePath(legacy);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        journal = new FileStream(JournalPath(legacy), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
    }

    public static TokenStore Open(string legacy, TokenStore? previous = null)
    {
        if (File.Exists(ClearPath(legacy))) FinishClear(legacy);
        var store = new TokenStore(legacy);
        try
        {
            store.Start(legacy, previous);
            return store;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    private void Start(string legacy, TokenStore? previous)
    {
        FileStream file;
        try { file = ReadBase(); }
        catch (FileNotFoundException) when (journal.Length == 0)
        {
            identity = Guid.NewGuid();
            WriteBase(TokenIndex.Load(legacy, migrating: true), replace: false);
            file = ReadBase();
        }
        using (file)
        {
            baseTime = File.GetLastWriteTimeUtc(path);
            try
            {
                image = new TokenImage(file);
                using var reader = new BinaryReader(image.Stream, Encoding.UTF8, leaveOpen: true);
                if (!reader.ReadBytes(4).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("token base layout");
                identity = new Guid(reader.ReadBytes(16));
                serial = reader.ReadInt64();
                // Same files as at the last successful close: carry just the summaries, offsets and
                // journal additions across passes. No handles, mapped pages or log buffers stay open.
                if (previous is { closed: true } && path == previous.path && identity == previous.identity && baseTime == previous.baseTime
                    && journal.Length == previous.committed && journal.Length < FoldAt && File.GetLastWriteTimeUtc(journal.Name) == previous.journalTime)
                {
                    Index = previous.Index;
                    Index.Catalog!.Image = image;
                    committed = previous.committed;
                    serial = previous.serial;
                    return;
                }
                image.Verify();
                Index = TokenIndex.ReadBase(image, reader);
            }
            catch (Exception e) when (Broken(e))
            {
                Preserve(path);
                throw;
            }
        }
        try { Replay(); }
        catch (Exception e) when (Broken(e))
        {
            Preserve(journal.Name);
            throw;
        }
        Index.DropExpiredKeys();
        Index.Track();
        if (committed >= FoldAt) Fold(legacy);
    }

    private FileStream ReadBase() => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    private static bool Broken(Exception e) =>
        e is InvalidDataException or EndOfStreamException or ArgumentException or FormatException or OverflowException;

    private static void Preserve(string file)
    {
        var version = (file, File.GetLastWriteTimeUtc(file));
        if (kept != version && StoreIssue.KeepBroken(file)) kept = version;
    }

    private void WriteBase(TokenIndex index, bool replace) => AtomicFile.Write(path, stream =>
    {
        using var hash = SHA256.Create();
        using var body = new CryptoStream(stream, hash, CryptoStreamMode.Write, leaveOpen: true);
        using var buffer = new BufferedStream(body, 64 << 10);
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic);
            writer.Write(identity.ToByteArray());
            writer.Write(serial);
            index.WriteBase(writer);
        }
        body.FlushFinalBlock();
        stream.Write(hash.Hash!);
        ((FileStream)stream).Flush(flushToDisk: true);
        image?.Dispose(); // release the old view before Windows renames the staging file over it
    }, overwrite: replace);

    internal void Fold(string legacy)
    {
        WriteBase(Index, replace: true);
        Trim(0);
        Start(legacy, null);
    }

    /// [byte count, its complement, base id, serial, changed rows, SHA-256 of everything before the seal].
    /// A failed append is retried at the same boundary. Only forget the pending rows after the flush.
    public void Save()
    {
        // Many checkpoints in a first count: grow one record buffer, not a fresh series of
        // large arrays on each save. A retry starts over even after a short write.
        var record = pending ??= new MemoryStream();
        record.SetLength(0);
        using var writer = new BinaryWriter(record, Encoding.UTF8, leaveOpen: true);
        writer.Write(0L);
        writer.Write(identity.ToByteArray());
        writer.Write(serial + 1);
        Index.WriteChanges(writer);
        int size = checked((int)record.Length + Seal);
        record.SetLength(size);
        var bytes = record.GetBuffer().AsSpan(0, size);
        BinaryPrimitives.WriteInt32LittleEndian(bytes, size);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], ~size);
        SHA256.HashData(bytes[..^Seal], bytes[^Seal..]);
        if (journal.Length != committed) Trim(committed);
        journal.Position = committed;
        journal.Write(bytes);
        journal.Flush(flushToDisk: true);
        committed += size;
        serial++;
        Index.Track();
    }

    private void Replay()
    {
        long folded = serial;
        Span<byte> seal = stackalloc byte[Seal];
        using var record = new MemoryStream();
        using var reader = new BinaryReader(record);
        using var header = new BinaryReader(journal, Encoding.UTF8, leaveOpen: true);
        while (journal.Length - journal.Position >= 8)
        {
            long start = journal.Position;
            int size = header.ReadInt32();
            if (header.ReadInt32() != ~size || size < 32 + Seal) throw new InvalidDataException("token record size");
            if (size > journal.Length - start) break;
            journal.Position = start;
            record.SetLength(size);
            var bytes = record.GetBuffer().AsSpan(0, size);
            journal.ReadExactly(bytes);
            SHA256.HashData(bytes[..^Seal], seal);
            if (!seal.SequenceEqual(bytes[^Seal..])) throw new InvalidDataException("token record checksum");
            if (new Guid(bytes[8..24]) != identity) throw new InvalidDataException("token record belongs to another base");
            long number = BinaryPrimitives.ReadInt64LittleEndian(bytes[24..]);
            if (number <= folded) continue;
            if (number != serial + 1) throw new InvalidDataException("missing token record");
            record.Position = 32;
            Index.ReadChanges(reader);
            if (record.Position != size - Seal) throw new InvalidDataException("token record end");
            serial = number;
            committed = journal.Position;
        }
        // A short final write isn't a commit. A whole record with a bad seal, on the other hand,
        // may be damaged history: preserve it and stop instead of discarding it or anything after it.
        if (committed != journal.Length) Trim(committed);
    }

    private void Trim(long length)
    {
        journal.SetLength(length);
        journal.Flush(flushToDisk: true);
        journal.Position = committed = length;
    }

    public void Dispose()
    {
        if (closed) return;
        pending?.Dispose();
        pending = null; // the closed store may be kept between passes
        image?.Dispose();
        journal.Dispose();
        journalTime = File.GetLastWriteTimeUtc(journal.Name);
        closed = true;
    }

    public static void Clear(string legacy)
    {
        // Remember the explicit clear until all three files are gone, even across a crash.
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(legacy))!);
        AtomicFile.WriteBytes(ClearPath(legacy), [1], durable: true);
        FinishClear(legacy);
    }

    private static void FinishClear(string legacy)
    {
        File.Delete(legacy);
        File.Delete(JournalPath(legacy));
        File.Delete(BasePath(legacy));
        File.Delete(ClearPath(legacy));
    }
}
