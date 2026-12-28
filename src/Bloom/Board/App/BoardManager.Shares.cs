using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Board.App;

/// The team chat and the shares of the open boards.
internal sealed partial class BoardManager
{
    private readonly Dictionary<string, BoardHostProcess> shares = new(StringComparer.Ordinal);

    /// A share's state changed (starting, live, stopped, failed).
    public event Action<BoardShareStatus>? ShareStatusChanged;

    /// Someone arrived in, was let into, left or was taken out of a share.
    public event Action<BoardSharePeers>? SharePeersChanged;

    /// A guest took or renewed a markdown card's soft lock.
    public event Action<BoardLeaseChanged>? LeaseChanged;

    /// A guest's pointer moved (board coordinates, checked finite and in range). Raised on the share's thread.
    public event Action<BoardCursorMoved>? CursorMoved;

    /// A guest's upload joined the board's assets (the board id): a card waiting for it can draw it now.
    public event Action<string>? AssetArrived;

    /// The team chat kept with the board, oldest first.
    public IReadOnlyList<BoardChatMessage> ReadChat(string boardId) => BoardChatLog.ReadAll(Entry(boardId).Session.Dir);

    /// The host's own team chat message: kept, told to the UI and sent sealed to the share's guests.
    public BoardChatMessage PostChat(string boardId, string text, string nick, string? mentionItemId = null)
    {
        var entry = Entry(boardId);
        var message = BoardChatLog.Clean(new BoardChatMessage(BoardOpFactory.NewId(), ActorId, nick, "host", text, mentionItemId,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        if (message.Text.Length == 0) throw new ArgumentException("A chat message needs text.", nameof(text));
        BoardChatLog.Append(entry.Session.Dir, message);
        Raise(ChatAppended, new BoardChatAppended(boardId, message, false));
        GetShare(boardId)?.PublishChat(message);
        return message;
    }

    /// A guest's message the share checked (its author is the guest's client id): kept once; false for an id seen before.
    internal bool AppendPeerChat(string boardId, BoardChatMessage message)
    {
        var entry = OpenEntry(boardId);
        if (!BoardChatLog.Append(entry.Session.Dir, message)) return false;
        Raise(ChatAppended, new BoardChatAppended(boardId, BoardChatLog.Clean(message), true));
        return true;
    }

    /// Starts sharing the board (opened when it is not): the server on this PC, then the transport. Throws when the
    /// board is shared already or the share could not start (nothing of it is left running then).
    public async Task<BoardHostProcess> StartShareAsync(string boardId, BoardShareOptions shareOptions, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shareOptions);
        BoardHostProcess process;
        lock (gate)
        {
            Entry(boardId);
            if (shares.ContainsKey(boardId)) throw new InvalidOperationException("The board is shared already.");
            // Every Tailscale route on this host uses the same dedicated HTTPS port.
            if (shareOptions.Transport == BoardShareTransport.TailscaleServe &&
                shares.Values.Any(s => s.Options.Transport == BoardShareTransport.TailscaleServe))
                throw new InvalidOperationException("Another board is using Tailscale Serve.");
            process = new BoardHostProcess(this, boardId, shareOptions, options.Log);
            shares[boardId] = process;
        }
        try
        {
            await process.StartAsync(ct).ConfigureAwait(false);
            return process;
        }
        catch
        {
            await StopShareAsync(boardId, process).ConfigureAwait(false);
            throw;
        }
    }

    /// Stops the board's share: every guest is let go, the transport comes down. False when it was not shared.
    public async Task<bool> StopShareAsync(string boardId, BoardHostProcess? expected = null)
    {
        BoardHostProcess? process;
        lock (gate)
            if (!shares.TryGetValue(boardId, out process) || (expected is not null && process != expected)) return false;
        try
        {
            await process.DisposeAsync().ConfigureAwait(false);
            return true;
        }
        finally
        {
            lock (gate)
                if (shares.TryGetValue(boardId, out var current) && current == process) shares.Remove(boardId);
        }
    }

    public BoardHostProcess? GetShare(string boardId)
    {
        lock (gate) return shares.TryGetValue(boardId, out var process) ? process : null;
    }

    /// Whether the board is shared now (the MCP asks before local files go onto it).
    public bool IsShared(string boardId)
    {
        lock (gate) return shares.ContainsKey(boardId);
    }

    internal void RaiseShareStatus(BoardShareStatus status) => Raise(ShareStatusChanged, status);

    internal void RaiseSharePeers(BoardSharePeers peers) => Raise(SharePeersChanged, peers);

    internal void RaiseLease(BoardLeaseChanged lease) => Raise(LeaseChanged, lease);

    internal void RaiseCursorMoved(BoardCursorMoved cursor) => Raise(CursorMoved, cursor);

    internal void RaiseAssetArrived(string boardId) => Raise(AssetArrived, boardId);

    private async Task StopAllSharesAsync()
    {
        List<BoardHostProcess> all;
        lock (gate)
        {
            all = [.. shares.Values];
            shares.Clear();
        }
        foreach (var process in all)
        {
            try
            {
                await process.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Log.Error("board share stop", e);
            }
        }
    }
}
