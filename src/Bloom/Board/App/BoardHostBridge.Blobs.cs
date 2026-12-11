using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// The share's files: the board's assets read out in sealed 10 MB chunks (only those the board uses, never a linked
/// file pin's local file), and a guest's upload kept chunk by chunk until the last one arrives, then checked whole
/// against its SHA-256 and moved into the assets. Each blob has its own lock (striped by name), so one big upload never
/// holds up another blob or a download; uploads waiting for chunks are counted per guest and dropped when idle.
internal sealed partial class BoardHostBridge
{
    /// Uploads waiting for their other chunks at one time.
    public const int MaxPendingBlobs = 32;

    /// Uploads one guest may have waiting at one time.
    public const int MaxPendingPerClient = 8;

    /// An upload no chunk reached for this long is dropped.
    public static readonly TimeSpan PendingIdle = TimeSpan.FromMinutes(2);

    /// The file in an upload's folder naming the index of its last (shorter than a whole) chunk.
    private const string LastMarker = "last";

    private const int BlobLockStripes = 64;

    private readonly object[] blobLocks = Enumerable.Range(0, BlobLockStripes).Select(_ => new object()).ToArray();
    private readonly object pendingGate = new();
    private readonly Dictionary<string, PendingUpload> pending = new(StringComparer.Ordinal);
    private readonly object referencedGate = new();
    private (BoardReducer? Reducer, int Applied, HashSet<string> Hashes) referenced = (null, -1, new HashSet<string>(StringComparer.Ordinal));

    /// The clock pending uploads are timed by (tests move it).
    internal Func<long> TickMs { get; set; } = () => Environment.TickCount64;

    /// How many uploads wait for chunks now.
    internal int PendingCount
    {
        get
        {
            lock (pendingGate) return pending.Count;
        }
    }

    public Task<byte[]?> ReadBlobChunkAsync(string sha256, int index, CancellationToken ct)
    {
        try
        {
            return Task.FromResult(ReadChunk(sha256, index));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board share blob read", e);
            return Task.FromResult<byte[]?>(null);
        }
    }

    public Task<bool> WriteBlobChunkAsync(string clientId, string sha256, int index, byte[] envelope, CancellationToken ct)
    {
        try
        {
            return Task.FromResult(WriteChunk(clientId, sha256, index, envelope));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or KeyNotFoundException or ObjectDisposedException)
        {
            Log.Error("board share blob write", e);
            return Task.FromResult(false);
        }
    }

    /// Deletes what uploads left behind (the share stopped).
    public void ClearUploads()
    {
        lock (pendingGate) pending.Clear();
        try
        {
            if (Directory.Exists(BlobRoot)) Directory.Delete(BlobRoot, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board share uploads", e);
        }
    }

    private object BlobLock(string sha256) => blobLocks[(int)((uint)StringComparer.Ordinal.GetHashCode(sha256) % BlobLockStripes)];

    private byte[]? ReadChunk(string sha256, int index)
    {
        if (!ChunkedBlob.IsValidSha256(sha256) || !ChunkedBlob.IsValidIndex(index)) return null;
        if (!ReferencedAssets().Contains(sha256)) return null;
        if (FindAsset(manager.ReadOpen(BoardId, s => s.Dir), sha256) is not { } file) return null;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        long length = stream.Length;
        if (length > ChunkedBlob.MaxBlobBytes || index >= ChunkedBlob.ChunkCount(length)) return null;
        long offset = (long)index * ChunkedBlob.ChunkSize;
        var plain = new byte[(int)Math.Max(0, Math.Min(ChunkedBlob.ChunkSize, length - offset))];
        stream.Seek(offset, SeekOrigin.Begin);
        stream.ReadExactly(plain);
        return BoardCrypto.Seal(key, plain, ChunkedBlob.Aad(BoardId, sha256, index));
    }

    /// The assets the shared board uses, worked out again only when an op was applied since (a chunk download never copies
    /// the board).
    internal HashSet<string> ReferencedAssets()
    {
        var (reducer, applied) = manager.ReadOpen(BoardId, s => (s.Reducer, s.Reducer.AppliedCount));
        lock (referencedGate)
            if (ReferenceEquals(referenced.Reducer, reducer) && referenced.Applied == applied) return referenced.Hashes;
        var (doc, atReducer, atApplied) = manager.ReadOpen(BoardId, s => (s.Snapshot(), s.Reducer, s.Reducer.AppliedCount));
        var hashes = BoardAssets.ReferencedAssets(BoardAssets.StripForShare(doc));
        lock (referencedGate) referenced = (atReducer, atApplied, hashes);
        return hashes;
    }

    /// Keeps one sealed chunk that opens as chunk `index` of `sha256` on this board; the file joins the assets once
    /// every chunk up to the last is there and the whole matches its hash (an upload's last chunk is always shorter than
    /// a whole one: a file of an exact multiple of 10 MB ends with an empty chunk, ChunkedBlob.SplitForUpload).
    private bool WriteChunk(string clientId, string sha256, int index, byte[] envelope)
    {
        if (!ChunkedBlob.IsValidSha256(sha256) || !ChunkedBlob.IsValidUploadIndex(index)) return false;
        byte[]? plain = ChunkedBlob.OpenChunk(key, BoardId, sha256, index, envelope);
        if (plain is null || plain.Length > ChunkedBlob.ChunkSize) return false;
        if (index == ChunkedBlob.MaxChunks && plain.Length != 0) return false; // past 200 MB only the empty last chunk
        string boardDir = manager.ReadOpen(BoardId, s => s.Dir);
        if (FindAsset(boardDir, sha256) is not null) return true; // the board has it already
        if (!Reserve(clientId, sha256, out var evicted)) return false;
        foreach (string gone in evicted) DropUpload(gone);
        bool finished = false;
        try
        {
            lock (BlobLock(sha256))
            {
                if (!IsPending(sha256)) return false; // dropped meanwhile
                if (ChunkedBlob.ChunkPath(BlobRoot, sha256, index) is not { } path) return false;
                string folder = Path.GetDirectoryName(path)!;
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(path, envelope);
                if (plain.Length < ChunkedBlob.ChunkSize) File.WriteAllText(Path.Combine(folder, LastMarker), Invariant(index));
                return TryFinish(boardDir, sha256, folder, out finished);
            }
        }
        finally
        {
            if (finished)
            {
                lock (pendingGate) pending.Remove(sha256);
                manager.RaiseAssetArrived(BoardId);
            }
        }
    }

    /// Takes a place for an upload (or touches the one it has): uploads idle for PendingIdle are dropped first, a guest
    /// with MaxPendingPerClient waiting gets no more, and at MaxPendingBlobs the one idle longest makes room. `evicted`:
    /// the uploads whose chunks are to be deleted.
    private bool Reserve(string clientId, string sha256, out List<string> evicted)
    {
        evicted = [];
        long now = TickMs();
        lock (pendingGate)
        {
            foreach (var (sha, upload) in pending.ToList())
            {
                if (now - upload.TouchedMs <= (long)PendingIdle.TotalMilliseconds) continue;
                pending.Remove(sha);
                evicted.Add(sha);
            }
            if (pending.TryGetValue(sha256, out var mine))
            {
                mine.TouchedMs = now;
                return true;
            }
            if (pending.Values.Count(p => p.ClientId == clientId) >= MaxPendingPerClient) return false;
            if (pending.Count >= MaxPendingBlobs)
            {
                var oldest = pending.MinBy(p => p.Value.TouchedMs);
                pending.Remove(oldest.Key);
                evicted.Add(oldest.Key);
            }
            pending[sha256] = new PendingUpload(clientId, now);
            return true;
        }
    }

    private bool IsPending(string sha256)
    {
        lock (pendingGate) return pending.ContainsKey(sha256);
    }

    /// Deletes an upload's chunks (it was dropped), under its blob's lock.
    private void DropUpload(string sha256)
    {
        lock (BlobLock(sha256))
        {
            if (IsPending(sha256)) return; // started again meanwhile
            string folder = Path.Combine(BlobRoot, sha256);
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("board share uploads", e);
            }
        }
    }

    /// False when the chunks make a file that is not the one they name (the upload is dropped). `finished`: the upload
    /// is over (kept in the assets, or dropped).
    private bool TryFinish(string boardDir, string sha256, string folder, out bool finished)
    {
        finished = false;
        string marker = Path.Combine(folder, LastMarker);
        if (!File.Exists(marker)
            || !int.TryParse(File.ReadAllText(marker), NumberStyles.None, CultureInfo.InvariantCulture, out int last)
            || !ChunkedBlob.IsValidUploadIndex(last)) return true;
        var chunks = new List<byte[]>(last + 1);
        for (int i = 0; i <= last; i++)
        {
            string path = ChunkedBlob.ChunkPath(BlobRoot, sha256, i)!;
            if (!File.Exists(path)) return true; // more to come
            chunks.Add(File.ReadAllBytes(path));
        }
        byte[] data;
        try
        {
            data = ChunkedBlob.Reassemble(key, BoardId, sha256, chunks);
        }
        catch (InvalidDataException)
        {
            Directory.Delete(folder, true);
            lock (pendingGate) pending.Remove(sha256);
            return false;
        }
        string extension = BoardWebImageFetcher.SniffImageExtension(data) is { } sniffed ? BoardAssets.NormalizeExtension(sniffed) : "bin";
        Directory.CreateDirectory(BoardAssets.AssetsDir(boardDir));
        AtomicFile.WriteBytes(BoardAssets.AssetPath(boardDir, sha256, extension), data, durable: false);
        Directory.Delete(folder, true);
        finished = true;
        EnsureNamesFor(boardDir, sha256);
        return true;
    }

    /// The live cards and stamps that name `sha256` get it under the name they read it by (an op may have come first).
    private void EnsureNamesFor(string boardDir, string sha256)
    {
        var doc = manager.ReadOpen(BoardId, s => s.Snapshot());
        var wanted = new List<(string? Sha, string? Ext)>();
        foreach (var item in doc.Items)
            if (item.DeletedAt is null) AddWanted(wanted, item);
        foreach (var stamp in doc.Stamps) AddWanted(wanted, stamp);
        CopyToWantedNames(boardDir, wanted, sha256);
    }

    private sealed class PendingUpload(string clientId, long touchedMs)
    {
        public string ClientId { get; } = clientId;

        public long TouchedMs { get; set; } = touchedMs;
    }
}
