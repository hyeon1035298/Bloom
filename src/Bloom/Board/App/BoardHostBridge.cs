using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Board.Host;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// The shared board as BoardHostServer sees it (IBoardHostBridge): the sealed snapshot of the board fit to leave this PC,
/// guests' envelopes opened, checked (BoardHostFrameValidator, then the role and what the op touches) and applied to the
/// live session or kept in the team chat, and the board's assets served and received as sealed chunks. What the server
/// relays to the others is the checked plaintext sealed again here (same sender-bound AAD), never the guest's own bytes.
/// Only a board that is open is touched: a closed one is never opened again from here.
internal sealed partial class BoardHostBridge : IBoardHostBridge
{
    public const int MaxSnapshotChat = 200;

    private readonly BoardManager manager;
    private readonly byte[] key;
    private readonly WaitingRoom room;
    private readonly ConcurrentDictionary<string, EditingLease> leases = new(StringComparer.Ordinal);

    /// `blobRoot`: where guests' uploads wait in chunks until the whole file is there (deleted when the share stops).
    public BoardHostBridge(BoardManager manager, string boardId, byte[] key, WaitingRoom room, string blobRoot, BoardSharePermissions permissions)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(permissions);
        if (key is not { Length: BoardCrypto.KeyBytes }) throw new ArgumentException("A board key is 32 bytes.", nameof(key));
        this.manager = manager;
        this.key = key;
        this.room = room;
        BoardId = boardId;
        BlobRoot = Path.GetFullPath(blobRoot);
        Permissions = permissions;
    }

    public string BoardId { get; }

    public string BlobRoot { get; }

    public BoardSharePermissions Permissions { get; }

    public bool AllowViewReview => Permissions.AllowViewReview;

    public bool AllowViewCursor => Permissions.AllowViewCursor;

    public bool AllowViewChat => Permissions.AllowViewChat;

    /// The markdown cards' soft locks guests hold now (item id → lease).
    public IReadOnlyDictionary<string, EditingLease> Leases => leases;

    public Task<byte[]> GetSnapshotAsync(CancellationToken ct) =>
        Task.FromResult(BoardCrypto.Seal(key, SnapshotJson(), BoardHostProtocol.Aad(BoardId, BoardHostProtocol.Snapshot)));

    /// The snapshot's plaintext: no path of this PC, no share settings, no AI thread id anywhere in it.
    internal byte[] SnapshotJson()
    {
        var (live, dir) = manager.ReadOpen(BoardId, s => (s.Snapshot(), s.Dir));
        var doc = BoardAssets.StripForShare(live);
        var assets = new List<BoardShareAsset>();
        foreach (string sha in BoardAssets.ReferencedAssets(doc).Order(StringComparer.Ordinal))
        {
            if (FindAsset(dir, sha) is not { } file) continue;
            long length = new FileInfo(file).Length;
            if (length > ChunkedBlob.MaxBlobBytes) continue;
            assets.Add(new BoardShareAsset(sha, Path.GetExtension(file).TrimStart('.'), length, ChunkedBlob.ChunkCount(length)));
        }
        var chat = BoardChatLog.ReadAll(dir);
        if (chat.Count > MaxSnapshotChat) chat = chat.GetRange(chat.Count - MaxSnapshotChat, MaxSnapshotChat);
        var snapshot = new BoardShareSnapshot(BoardShareSnapshot.CurrentVersion, doc, assets, chat, Permissions, BoardHostServer.HostSender);
        return JsonSerializer.SerializeToUtf8Bytes(snapshot, BoardJson.Line);
    }

    public Task<byte[]?> AcceptFrameAsync(string clientId, ShareRole role, string channel, byte[] envelope, CancellationToken ct)
    {
        try
        {
            return Task.FromResult(Accept(clientId, role, channel, envelope));
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException or JsonException or IOException or UnauthorizedAccessException or BoardMcpException)
        {
            Log.Error("board share frame", e);
            return Task.FromResult<byte[]?>(null);
        }
    }

    /// The envelope the server relays in place of the guest's; null when it is refused.
    private byte[]? Accept(string clientId, ShareRole role, string channel, byte[] envelope)
    {
        if (room.Get(clientId) is not { State: AdmissionState.Approved } peer || peer.Role != role) return null;
        if (!BoardHostProtocol.MaySend(role, channel, AllowViewReview, AllowViewCursor, AllowViewChat)) return null;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!BoardHostFrameValidator.TryValidateInbound(key, BoardId, clientId, peer.Nick, role, channel, envelope, now, out byte[] plain)) return null;
        byte[]? relay = channel switch
        {
            BoardHostProtocol.Op => AcceptOp(clientId, peer.Nick, role, plain, review: false),
            BoardHostProtocol.Review => AcceptOp(clientId, peer.Nick, role, plain, review: true),
            BoardHostProtocol.Lease => AcceptLease(plain),
            BoardHostProtocol.Chat => AcceptChat(plain, now),
            BoardHostProtocol.Cursor => AcceptCursor(clientId, peer.Nick, plain),
            _ => null,
        };
        return relay is null ? null : BoardCrypto.Seal(key, relay, BoardHostProtocol.Aad(BoardId, channel, clientId));
    }

    /// An op the validator let through, checked against the board: an upsert never lands on another kind's id (that
    /// would rewrite a card through a stamp), and on the review channel a view link only adds new marks and takes away
    /// only its own (every field of the mark written by this guest). Its assets get the names it reads them by before
    /// the board shows it.
    private byte[]? AcceptOp(string clientId, string nick, ShareRole role, byte[] plain, bool review)
    {
        var op = JsonSerializer.Deserialize<BoardOp>(plain, BoardJson.Line);
        if (op is not { IsWellFormed: true }) return null;
        BoardEntityKind? existing = null;
        if (OpKinds.IsUpsert(op.Kind) || review)
        {
            (existing, bool own) = manager.ReadOpen(BoardId, s => s.Snapshot().Clocks.TryGetValue(op.TargetId, out var clock) && clock is not null
                ? ((BoardEntityKind?)clock.Kind, WrittenOnlyBy(clock, clientId))
                : (null, false));
            if (existing is { } kind && kind != OpKinds.EntityOf(op.Kind)) return null;
            if (review && role == ShareRole.View && (OpKinds.IsUpsert(op.Kind) ? existing is not null : !own)) return null;
        }
        EnsureAssetNames(op);
        if (op.Field == BoardUiOps.StateField)
        {
            // A stale viewer can still send password input. Relay only the state the host accepted.
            if (!manager.ReadOpen(BoardId, s => s.Reducer.FindItem(op.TargetId) is { DeletedAt: null, Ui: not null })) return null;
            var applied = manager.ApplyRemote(BoardId, [op], clientId);
            return applied.Count == 1 ? JsonSerializer.SerializeToUtf8Bytes(applied[0], BoardJson.Line) : null;
        }
        manager.ApplyRemote(BoardId, [op], clientId);
        if (existing is null && op.Kind == OpKind.UpsertItem && op.Value?.Deserialize<BoardItem>(BoardJson.Line) is { Image: { } image } item)
            _ = Task.Run(() => StampUpload(item.Id, image, nick));
        return plain;
    }

    /// A guest's new picture gets, as the host's own write every participant receives, the guest's nickname and its
    /// colour strip made here from the uploaded file (the validator dropped any the guest sent).
    private void StampUpload(string itemId, BoardImage image, string nick)
    {
        try
        {
            string dir = manager.ReadOpen(BoardId, s => s.Dir);
            var palette = BoardImagePalette.Of(FindAsset(dir, image.AssetHash));
            manager.ApplySystem(BoardId, manager.ReadOpen(BoardId, s => new[]
            {
                s.Ops.SetField(itemId, "image.addedBy", nick),
                s.Ops.SetField(itemId, "image.paletteHex", palette),
            }));
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board upload stamp", e); // the board closed meanwhile: the card keeps no name or strip
        }
    }

    private byte[]? AcceptLease(byte[] plain)
    {
        using var doc = JsonDocument.Parse(plain);
        var root = doc.RootElement;
        if (!root.TryGetProperty("itemId", out var idElement) || idElement.GetString() is not { Length: > 0 } itemId
            || !root.TryGetProperty("lease", out var leaseElement)) return null;
        var lease = leaseElement.Deserialize<EditingLease>(BoardJson.Line);
        if (lease is null) return null;
        bool markdown = manager.ReadOpen(BoardId, s => s.Reducer.FindItem(itemId) is { DeletedAt: null, Kind: BoardItemKind.Markdown });
        if (!markdown) return null;
        leases[itemId] = lease;
        manager.RaiseLease(new BoardLeaseChanged(BoardId, itemId, lease));
        return plain;
    }

    /// Kept with the host's clock as its time, and relayed so; a message id seen before is not kept or relayed again.
    private byte[]? AcceptChat(byte[] plain, long now)
    {
        var message = JsonSerializer.Deserialize<BoardChatMessage>(plain, BoardJson.Line);
        if (message is null) return null;
        var kept = message with { CreatedAt = now };
        return manager.AppendPeerChat(BoardId, kept) ? JsonSerializer.SerializeToUtf8Bytes(BoardChatLog.Clean(kept), BoardJson.Line) : null;
    }

    /// Whether every field of a mark was last written by `actorId` (a mark the host or another guest touched is not
    /// that guest's alone any more).
    private static bool WrittenOnlyBy(BoardClock clock, string actorId)
    {
        if (clock.Fields.Count == 0) return false;
        foreach (var stamp in clock.Fields.Values)
            if (!string.Equals(stamp.ActorId, actorId, StringComparison.Ordinal)) return false;
        return true;
    }

    /// A guest's pointer: told to the host's board view and relayed as {x, y} (and its laser press) only.
    private byte[]? AcceptCursor(string clientId, string nick, byte[] plain)
    {
        if (!BoardHostFrameValidator.TryReadCursor(plain, out var pointer) || !manager.IsOpen(BoardId)) return null;
        manager.RaiseCursorMoved(new BoardCursorMoved(BoardId, clientId, nick, pointer.X, pointer.Y, pointer.Laser));
        return BoardHostFrameValidator.CursorJson(pointer);
    }

    /// The board's asset `sha256.*` in its assets folder (never outside it); null when there is none.
    internal static string? FindAsset(string boardDir, string sha256)
    {
        if (!ChunkedBlob.IsValidSha256(sha256)) return null;
        string assets = Path.TrimEndingDirectorySeparator(Path.GetFullPath(BoardAssets.AssetsDir(boardDir))) + Path.DirectorySeparatorChar;
        if (!Directory.Exists(assets)) return null;
        foreach (string file in Directory.EnumerateFiles(assets, sha256 + ".*"))
        {
            string full = Path.GetFullPath(file);
            if (BoardAssets.IsAssetName(Path.GetFileName(full)) && full.StartsWith(assets, StringComparison.OrdinalIgnoreCase)) return full;
        }
        return null;
    }

    /// An op naming an asset under an extension it was not uploaded with (a guest's upload is kept under its sniffed
    /// type): the file is copied to the name the board reads it by.
    private void EnsureAssetNames(BoardOp op)
    {
        if (op.Value is not { ValueKind: JsonValueKind.Object } value) return;
        var wanted = new List<(string? Sha, string? Ext)>();
        if (op.Kind == OpKind.UpsertItem && value.Deserialize<BoardItem>(BoardJson.Line) is { } item) AddWanted(wanted, item);
        else if (op.Kind == OpKind.UpsertStamp && value.Deserialize<BoardStamp>(BoardJson.Line) is { } stamp) AddWanted(wanted, stamp);
        if (wanted.Count == 0) return;
        CopyToWantedNames(manager.ReadOpen(BoardId, s => s.Dir), wanted, null);
    }

    /// The (sha, extension) pairs a card names its assets by.
    private static void AddWanted(List<(string? Sha, string? Ext)> wanted, BoardItem item)
    {
        wanted.Add((item.Image?.AssetHash, item.Image?.Extension));
        wanted.Add((item.Compare?.AssetHashA, item.Compare?.ExtensionA));
        wanted.Add((item.Compare?.AssetHashB, item.Compare?.ExtensionB));
        wanted.Add((item.Typo?.AssetHash, item.Typo?.AssetExtension));
        if (item.FilePin is { StorageMode: FilePinStorageMode.Embedded } pin) wanted.Add((pin.Sha256, pin.Extension));
    }

    private static void AddWanted(List<(string? Sha, string? Ext)> wanted, BoardStamp stamp) =>
        wanted.Add((stamp.CustomAssetHash, stamp.CustomAssetExtension));

    /// Each asset copied to the name a card reads it by, when it is there under another; only `onlySha` when given.
    /// True when a copy was made.
    private bool CopyToWantedNames(string dir, List<(string? Sha, string? Ext)> wanted, string? onlySha)
    {
        bool copied = false;
        foreach (var (sha, ext) in wanted)
        {
            if (!BoardAssets.IsSha256(sha) || ext is null || (onlySha is not null && sha != onlySha)) continue;
            lock (BlobLock(sha!))
            {
                string target = BoardAssets.AssetPath(dir, sha!, ext);
                if (File.Exists(target) || FindAsset(dir, sha!) is not { } source) continue;
                File.Copy(source, target);
                copied = true;
            }
        }
        return copied;
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
