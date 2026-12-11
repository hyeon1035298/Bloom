using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Board.Host;

/// What a share link lets its holder do: look (and, when the host allows it, leave review marks), or edit.
internal enum ShareRole
{
    View,
    Edit,
}

/// One participant as the others see them: never more than the id, the nickname they typed and their role.
internal sealed record PeerInfo(string Id, string Nick, string Role);

/// One WebSocket text message between the host and a participant. Only `Data` of a "ciphertext" frame carries board
/// content, and always as a sealed envelope (base64); every other field is plain routing metadata.
internal sealed record HostFrame(
    string Type,
    string? Channel = null,
    string? Data = null,
    string? From = null,
    string? ClientId = null,
    string? Role = null,
    string? Reason = null,
    string? Pin = null,
    bool? PinRequired = null,
    string? BlobTicket = null,
    IReadOnlyList<PeerInfo>? Peers = null);

/// The wire between `--board-host` and its participants: frame types, the channels encrypted content travels on, who may
/// send on which channel, and the AAD labels that bind each envelope to its board and channel.
internal static class BoardHostProtocol
{
    // frame types: the only plaintext kinds on the wire
    public const string Hello = "hello";        // client → host: PIN (optional); host → client: who is here
    public const string Waiting = "waiting";    // host → client: wait for the host's approval
    public const string Approved = "approved";  // host → client: your id and role; data follows
    public const string Rejected = "rejected";  // host → client: refused, revoked or the share stopped; the socket closes
    public const string Ciphertext = "ciphertext"; // either way: one sealed envelope on a channel
    public const string Ping = "ping";          // either way: keep-alive, answered with a ping
    public const string Error = "error";        // host → client: a frame that was not taken, and why

    // channels of "ciphertext" frames
    public const string Snapshot = "snapshot";  // host → client only: the whole board when admitted
    public const string Op = "op";              // board changes: edit only
    public const string Lease = "lease";        // a markdown card's soft lock (editingBy): edit only
    public const string Review = "review";      // pin comments, stamps, marks: edit, or view when the host allows
    public const string Chat = "chat";          // team chat messages: edit, or view when the host allows
    public const string Cursor = "cursor";      // ephemeral pointers: relayed, never stored

    /// The largest WebSocket message a participant may send.
    public const int MaxInboundMessageBytes = 4 * 1024 * 1024;

    /// The largest envelope a participant may send on a channel (its base64 fits in MaxInboundMessageBytes).
    public const int MaxInboundEnvelopeBytes = 2 * 1024 * 1024;

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 8,
    };

    public static string RoleName(ShareRole role) => role == ShareRole.Edit ? "edit" : "view";

    /// The AAD an envelope on `channel` of `boardId` is sealed with.
    public static string Aad(string boardId, string channel) => boardId + ":" + channel;

    /// Sender-bound AAD preventing a peer from attributing a ciphertext envelope to another sender.
    public static string Aad(string boardId, string channel, string senderId) => boardId + ":" + channel + ":" + senderId;

    public static bool IsKnownType(string? type) =>
        type is Hello or Waiting or Approved or Rejected or Ciphertext or Ping or Error;

    /// Whether a participant with `role` may send on `channel`. The snapshot is the host's alone.
    public static bool MaySend(ShareRole role, string? channel, bool viewReview, bool viewCursor, bool viewChat = true) => channel switch
    {
        Op or Lease => role == ShareRole.Edit,
        Review => role == ShareRole.Edit || viewReview,
        Chat => role == ShareRole.Edit || viewChat,
        Cursor => role == ShareRole.Edit || viewCursor,
        _ => false,
    };

    /// Channels the host keeps (handed to the bridge before they are relayed); cursors are only relayed.
    public static bool IsStored(string channel) => channel is Op or Lease or Review or Chat;

    public static byte[] Encode(HostFrame frame) => JsonSerializer.SerializeToUtf8Bytes(frame, Wire);

    /// The frame in `json`; null when it is not JSON, not a frame or of a type the wire does not have.
    public static HostFrame? Decode(ReadOnlySpan<byte> json)
    {
        HostFrame? frame;
        try
        {
            frame = JsonSerializer.Deserialize<HostFrame>(json, Wire);
        }
        catch (JsonException)
        {
            return null;
        }
        return frame is not null && IsKnownType(frame.Type) ? frame : null;
    }

    /// A "ciphertext" frame for `envelope`.
    public static HostFrame Sealed(string channel, ReadOnlySpan<byte> envelope, string? from) =>
        new(Ciphertext, Channel: channel, Data: Convert.ToBase64String(envelope), From: from);

    /// The envelope of a "ciphertext" frame; null when its data is missing, not base64, too large or not an envelope.
    public static byte[]? EnvelopeOf(HostFrame frame, int maxBytes = MaxInboundEnvelopeBytes)
    {
        if (frame.Data is not { Length: > 0 } data || data.Length > ((long)maxBytes + 2) / 3 * 4 + 4) return null;
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(data);
        }
        catch (FormatException)
        {
            return null;
        }
        return bytes.Length <= maxBytes && BoardCrypto.IsEnvelope(bytes) ? bytes : null;
    }
}
