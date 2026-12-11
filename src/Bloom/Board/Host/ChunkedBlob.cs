using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Host;

/// One file sealed for sharing: its SHA-256 (of the plaintext), its length and its sealed chunks in order.
internal sealed record EncryptedBlob(string Sha256, long Length, IReadOnlyList<byte[]> Chunks);

/// Files (pinned assets) cross the share in ChunkSize pieces, each sealed on its own with AAD
/// "{boardId}:blob:{sha256}:{index}", so a free tunnel's per-request cap is never reached and no chunk can be swapped for
/// another blob's, another position's or another board's. A blob is named only by its lowercase SHA-256 hex, which is
/// all a request may use to reach it: nothing else gets near a path.
internal static class ChunkedBlob
{
    public const int ChunkSize = 10 * 1024 * 1024;
    public const long MaxBlobBytes = 200L * 1024 * 1024;
    public const int MaxChunks = (int)(MaxBlobBytes / ChunkSize);

    /// The largest sealed chunk there is.
    public const int MaxEnvelopeBytes = ChunkSize + BoardCrypto.HeaderBytes;

    /// Exactly 64 lowercase hex digits (`^[0-9a-f]{64}$`).
    public static bool IsValidSha256(string? hex)
    {
        if (hex is not { Length: 64 }) return false;
        foreach (char c in hex)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return true;
    }

    public static bool IsValidIndex(int index) => index is >= 0 and < MaxChunks;

    /// An index an upload may use: one more than a download, as an upload always ends with a chunk shorter than ChunkSize
    /// and a file of exactly MaxBlobBytes ends with an empty chunk at MaxChunks (only an empty one is taken there).
    public static bool IsValidUploadIndex(int index) => index is >= 0 and <= MaxChunks;

    public static string Aad(string boardId, string sha256, int index) => $"{boardId}:blob:{sha256}:{index}";

    /// How many chunks a blob of `length` bytes takes (an empty one still has one).
    public static int ChunkCount(long length) => length <= 0 ? 1 : (int)((length + ChunkSize - 1) / ChunkSize);

    /// How many chunks an upload of `length` bytes sends: its last chunk is always shorter than ChunkSize, so a file of an
    /// exact multiple of ChunkSize ends with an empty one (the host knows the upload is whole when that last one arrives).
    public static int UploadChunkCount(long length) => length <= 0 ? 1 : (int)(length / ChunkSize) + 1;

    /// Seals `data` as an upload sends it: Split's chunks, then the empty last chunk when the length is an exact multiple of
    /// ChunkSize (UploadChunkCount).
    public static EncryptedBlob SplitForUpload(ReadOnlySpan<byte> key, string boardId, ReadOnlySpan<byte> data)
    {
        var blob = Split(key, boardId, data);
        if (UploadChunkCount(data.Length) == blob.Chunks.Count) return blob;
        var chunks = new List<byte[]>(blob.Chunks) { BoardCrypto.Seal(key, ReadOnlySpan<byte>.Empty, Aad(boardId, blob.Sha256, blob.Chunks.Count)) };
        return blob with { Chunks = chunks };
    }

    public static string Sha256Hex(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));

    /// Seals `data` into chunks.
    public static EncryptedBlob Split(ReadOnlySpan<byte> key, string boardId, ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxBlobBytes) throw new ArgumentException($"A shared file is at most {MaxBlobBytes / (1024 * 1024)} MB.", nameof(data));
        string sha = Sha256Hex(data);
        int count = ChunkCount(data.Length);
        var chunks = new List<byte[]>(count);
        for (int i = 0; i < count; i++)
        {
            int start = i * ChunkSize;
            chunks.Add(BoardCrypto.Seal(key, data.Slice(start, Math.Min(ChunkSize, data.Length - start)), Aad(boardId, sha, i)));
        }
        return new EncryptedBlob(sha, data.Length, chunks);
    }

    /// Seals a stream into chunks: hashed first (the AAD names the hash), then read again chunk by chunk when it can
    /// seek, held in memory up to MaxBlobBytes when it can't.
    public static async Task<EncryptedBlob> SplitAsync(Stream input, byte[] key, string boardId, CancellationToken ct)
    {
        if (!input.CanSeek)
        {
            using var copy = new MemoryStream();
            var piece = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(piece.AsMemory(), ct).ConfigureAwait(false)) > 0)
            {
                if (copy.Length + n > MaxBlobBytes) throw new ArgumentException("The shared file is too large.", nameof(input));
                copy.Write(piece, 0, n);
            }
            return Split(key, boardId, copy.GetBuffer().AsSpan(0, (int)copy.Length));
        }
        long start = input.Position;
        long length = input.Length - start;
        if (length > MaxBlobBytes) throw new ArgumentException("The shared file is too large.", nameof(input));
        string sha;
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var piece = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(piece.AsMemory(), ct).ConfigureAwait(false)) > 0) hash.AppendData(piece, 0, n);
            sha = Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        input.Position = start;
        int count = ChunkCount(length);
        var chunks = new List<byte[]>(count);
        var buffer = new byte[(int)Math.Min(ChunkSize, Math.Max(length, 0))];
        for (int i = 0; i < count; i++)
        {
            int want = (int)Math.Min(ChunkSize, length - (long)i * ChunkSize);
            await input.ReadExactlyAsync(buffer.AsMemory(0, want), ct).ConfigureAwait(false);
            chunks.Add(BoardCrypto.Seal(key, buffer.AsSpan(0, want), Aad(boardId, sha, i)));
        }
        CryptographicOperations.ZeroMemory(buffer);
        return new EncryptedBlob(sha, length, chunks);
    }

    /// Opens one chunk; null when it is not chunk `index` of `sha256` on this board under this key.
    public static byte[]? OpenChunk(ReadOnlySpan<byte> key, string boardId, string sha256, int index, ReadOnlySpan<byte> envelope) =>
        BoardCrypto.TryOpen(key, envelope, Aad(boardId, sha256, index), out var plain) ? plain : null;

    /// The file again from its chunks (a download's, or an upload's with its empty last chunk), checked against its
    /// SHA-256; throws InvalidDataException when a chunk does not open, the hash is not valid, or the result is not the
    /// file it names.
    public static byte[] Reassemble(ReadOnlySpan<byte> key, string boardId, string sha256, IReadOnlyList<byte[]> chunks)
    {
        if (!IsValidSha256(sha256)) throw new InvalidDataException("Not a blob name.");
        if (chunks.Count is 0 || chunks.Count > MaxChunks + 1) throw new InvalidDataException("Not a blob's chunk count.");
        using var whole = new MemoryStream();
        for (int i = 0; i < chunks.Count; i++)
        {
            byte[] plain = OpenChunk(key, boardId, sha256, i, chunks[i]) ?? throw new InvalidDataException($"Chunk {i} does not open.");
            if (plain.Length > ChunkSize || (i < chunks.Count - 1 && plain.Length != ChunkSize)) throw new InvalidDataException($"Chunk {i} is not a whole chunk.");
            if (i == MaxChunks && plain.Length != 0) throw new InvalidDataException("The file is larger than a shared file may be.");
            whole.Write(plain);
        }
        byte[] data = whole.ToArray();
        if (!string.Equals(Sha256Hex(data), sha256, StringComparison.Ordinal)) throw new InvalidDataException("The file is not the one its name says.");
        return data;
    }

    /// Where upload chunk `index` of `sha256` lives under `root` (`root\<sha256>\<index>.chunk`); null for any name or
    /// index that is not one (IsValidUploadIndex), so a request can never reach outside `root`.
    public static string? ChunkPath(string root, string sha256, int index)
    {
        if (!IsValidSha256(sha256) || !IsValidUploadIndex(index)) return null;
        string full = Path.GetFullPath(Path.Combine(root, sha256, index + ".chunk"));
        string bounds = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        return full.StartsWith(bounds, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
