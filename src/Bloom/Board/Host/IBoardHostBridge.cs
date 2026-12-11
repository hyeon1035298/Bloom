using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Host;

/// What `BoardHostServer` asks of the board it shares. Everything that crosses this line is already sealed with the
/// board key (BoardCrypto): the server relays and stores envelopes, it never needs the key itself.
internal interface IBoardHostBridge
{
    /// The shared board's id (the `/b/<boardId>` page and every AAD label).
    string BoardId { get; }

    /// View links may send on the review channel (pin comments, stamps, marks).
    bool AllowViewReview { get; }

    /// View links' pointers are relayed to the others.
    bool AllowViewCursor { get; }

    /// View links may send on the E2EE chat channel.
    bool AllowViewChat { get; }

    /// The whole board now, sealed with AAD BoardHostProtocol.Aad(BoardId, Snapshot).
    Task<byte[]> GetSnapshotAsync(CancellationToken ct);

    /// A participant's envelope on any channel (op, lease, review, chat, cursor): opened, checked and, for a stored
    /// channel, kept. Returns what the server relays to the others in its place: the cleaned plaintext sealed again with
    /// the same sender-bound AAD (BoardHostProtocol.Aad(BoardId, channel, clientId)), never the participant's own bytes;
    /// null refuses it (it is then neither kept nor relayed). The role was already checked against the channel.
    Task<byte[]?> AcceptFrameAsync(string clientId, ShareRole role, string channel, byte[] envelope, CancellationToken ct);

    /// One sealed chunk of the blob `sha256` (ChunkedBlob), null when there is none.
    Task<byte[]?> ReadBlobChunkAsync(string sha256, int index, CancellationToken ct);

    /// Keeps one sealed chunk the editor `clientId` uploaded; false refuses it.
    Task<bool> WriteBlobChunkAsync(string clientId, string sha256, int index, byte[] envelope, CancellationToken ct);
}
