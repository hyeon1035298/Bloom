using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bloom.Board.Core;
using Bloom.Board.Host;

namespace Bloom.Board.App;

/// What the host's sealed snapshot holds (channel "snapshot", AAD BoardHostProtocol.Aad(boardId, "snapshot")): the board
/// fit to leave this PC (BoardAssets.StripForShare), the assets a guest may fetch as chunked blobs, the recent team chat,
/// what view links may do, and the sender id the host's own envelopes carry.
internal sealed record BoardShareSnapshot(
    int Version,
    BoardDoc Board,
    IReadOnlyList<BoardShareAsset> Assets,
    IReadOnlyList<BoardChatMessage> Chat,
    BoardSharePermissions Permissions,
    string HostSender)
{
    public const int CurrentVersion = 1;
}

/// One asset a guest fetches from `/blob/<Sha256>/<i>` for i in 0..Chunks-1 (ChunkedBlob, sealed per chunk).
internal sealed record BoardShareAsset(string Sha256, string Extension, long Length, int Chunks);

internal sealed record BoardSharePermissions(bool AllowViewReview, bool AllowViewCursor, bool AllowViewChat);

/// The plaintexts of the share, both ways. A guest sends one BoardOp per "op"/"review" envelope (sealed with the
/// sender-bound AAD Aad(boardId, channel, its client id)); the host sends a JSON array of ops per "op" envelope, at most
/// MaxOpsPerEnvelope, sealed with Aad(boardId, channel, BoardHostServer.HostSender) — the relay's `from` — so one
/// change of many cards never fills a guest's send queue. Chat is one BoardChatMessage per envelope either way.
internal static class BoardShareWire
{
    public const int MaxOpsPerEnvelope = 256;

    /// Plaintext bytes one host envelope stays under (a guest's message cap is BoardHostProtocol.MaxInboundMessageBytes).
    public const int MaxEnvelopePlainBytes = 1024 * 1024;

    public static string HostAad(string boardId, string channel) => BoardHostProtocol.Aad(boardId, channel, BoardHostServer.HostSender);

    /// The host's ops as envelopes, host-only fields emptied out of each.
    public static List<byte[]> SealOps(byte[] key, string boardId, IReadOnlyList<BoardOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        var envelopes = new List<byte[]>();
        var batch = new List<BoardOp>();
        long size = 2;
        void Flush()
        {
            if (batch.Count == 0) return;
            envelopes.Add(BoardCrypto.Seal(key, JsonSerializer.SerializeToUtf8Bytes(batch, BoardJson.Line), HostAad(boardId, BoardHostProtocol.Op)));
            batch.Clear();
            size = 2;
        }
        foreach (var op in ops)
        {
            var clean = BoardAssets.StripOpForShare(op);
            long length = BoardJson.OpLine(clean).Length + 1;
            if (batch.Count > 0 && (batch.Count >= MaxOpsPerEnvelope || size + length > MaxEnvelopePlainBytes)) Flush();
            batch.Add(clean);
            size += length;
        }
        Flush();
        return envelopes;
    }

    /// The ops of a host envelope (what the viewer does); null when it does not open as one.
    public static List<BoardOp>? OpenHostOps(byte[] key, string boardId, byte[] envelope)
    {
        if (!BoardCrypto.TryOpen(key, envelope, HostAad(boardId, BoardHostProtocol.Op), out var plain)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<BoardOp>>(plain, BoardJson.Line)?.Where(o => o is { IsWellFormed: true }).ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static byte[] SealChat(byte[] key, string boardId, BoardChatMessage message) =>
        BoardCrypto.Seal(key, JsonSerializer.SerializeToUtf8Bytes(message, BoardJson.Line), HostAad(boardId, BoardHostProtocol.Chat));

    /// A guest's op as it sends it (tests, and the reference for the web viewer).
    public static byte[] SealGuestOp(byte[] key, string boardId, string channel, string clientId, BoardOp op) =>
        BoardCrypto.Seal(key, JsonSerializer.SerializeToUtf8Bytes(op, BoardJson.Line), BoardHostProtocol.Aad(boardId, channel, clientId));

    public static byte[] SealGuestChat(byte[] key, string boardId, string clientId, BoardChatMessage message) =>
        BoardCrypto.Seal(key, JsonSerializer.SerializeToUtf8Bytes(message, BoardJson.Line), BoardHostProtocol.Aad(boardId, BoardHostProtocol.Chat, clientId));

    /// The snapshot a guest gets; null when it does not open.
    public static BoardShareSnapshot? OpenSnapshot(byte[] key, string boardId, byte[] envelope)
    {
        if (!BoardCrypto.TryOpen(key, envelope, BoardHostProtocol.Aad(boardId, BoardHostProtocol.Snapshot), out var plain)) return null;
        try
        {
            return JsonSerializer.Deserialize<BoardShareSnapshot>(plain, BoardJson.Line);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
