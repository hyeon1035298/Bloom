using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Core;

namespace Bloom.Board.App;

/// How the host shares a board. The waiting room is on by default (each guest waits for the host); a PIN is 4–6 digits,
/// 5 wrong tries reject a guest (WaitingRoom). View links may point by default, chat by default, review only when allowed.
internal sealed record BoardShareOptions
{
    public BoardShareTransport Transport { get; init; } = BoardShareTransport.CloudflareTunnel;

    public bool RequireApproval { get; init; } = true;

    public string? Pin { get; init; }

    /// Make an edit link as well as the view link.
    public bool AllowEdit { get; init; }

    public bool AllowViewReview { get; init; }

    public bool AllowViewCursor { get; init; } = true;

    public bool AllowViewChat { get; init; } = true;

    /// The web review viewer's page (`GET /b/<boardId>`); null: a placeholder page.
    public Func<string>? ViewerHtml { get; init; }

    /// Replaces the transport Transport names (tests, or a transport made elsewhere).
    public IBoardShareTransport? TransportOverride { get; init; }
}

/// One board's share, start to stop: a new 32-byte key (only ever in the links' #k= fragment, never logged), the role
/// tokens, the waiting room, the loopback server with its bridge to the live board, and the transport that makes it
/// reachable. Stopping revokes everyone, takes the transport down, deletes the uploads in waiting and wipes the key.
internal sealed class BoardHostProcess : IAsyncDisposable
{
    private const string DefaultViewer = "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Bloom Board</title><body><p>Bloom Board</p></body></html>";

    private readonly BoardManager manager;
    private readonly BoardShareOptions options;
    private readonly Action<string> log;
    private readonly object gate = new();
    private readonly object announceGate = new();
    private readonly CancellationTokenSource stopCts = new(); // canceled by DisposeAsync: a start still on its way gives up
    private byte[]? key;
    private WaitingRoom? room;
    private BoardHostBridge? bridge;
    private BoardHostServer? server;
    private IBoardShareTransport? transport;
    private BoardShareState state = BoardShareState.Stopped;
    private bool stopRequested;
    private int started;

    internal BoardHostProcess(BoardManager manager, string boardId, BoardShareOptions options, Action<string>? log)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(options);
        if (!ShareLink.IsId(boardId)) throw new ArgumentException("Not a board id.", nameof(boardId));
        if (options.Pin is not null && !WaitingRoom.IsValidPin(options.Pin)) throw new ArgumentException("A PIN is 4 to 6 digits.", nameof(options));
        this.manager = manager;
        this.options = options;
        this.log = log ?? Log.Write;
        BoardId = boardId;
        BlobRoot = Path.Combine(manager.Store.RootDir, ".share", boardId);
    }

    public string BoardId { get; }

    public BoardShareOptions Options => options;

    /// Where guests' uploads wait for their other chunks.
    public string BlobRoot { get; }

    public BoardShareState State
    {
        get
        {
            lock (gate) return state;
        }
    }

    public bool IsLive => State == BoardShareState.Live;

    /// The view link, key in its fragment: to copy for the user, never to log (ShareLink.ForLog).
    public ShareLink? ViewLink { get; private set; }

    /// The edit link when AllowEdit.
    public ShareLink? EditLink { get; private set; }

    public Uri? PublicOrigin { get; private set; }

    /// The loopback port the server listens on.
    public int? LocalPort => server?.Port;

    public WaitingRoom? Room => room;

    public BoardHostBridge? Bridge => bridge;

    public IReadOnlyList<WaitingClient> Peers => room?.ListClients() ?? [];

    /// Starts once; a second call throws. On failure everything it started is stopped again and the state is Failed.
    /// A DisposeAsync while it starts cancels the start (the transport's too): it is never Live then, and it throws.
    public async Task StartAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("The share was started already.");
        lock (gate)
        {
            if (stopRequested) throw new ObjectDisposedException(nameof(BoardHostProcess), "The share was stopped before it started.");
            state = BoardShareState.Starting;
        }
        Announce(BoardShareState.Starting, null);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, stopCts.Token);
        try
        {
            key = BoardCrypto.NewKey();
            string viewToken = BoardCrypto.NewToken();
            string? editToken = options.AllowEdit ? BoardCrypto.NewToken() : null;
            room = new WaitingRoom(options.RequireApproval, options.Pin);
            room.Changed += OnRoom;
            room.Left += OnRoom;
            bridge = new BoardHostBridge(manager, BoardId, key, room, BlobRoot,
                new BoardSharePermissions(options.AllowViewReview, options.AllowViewCursor, options.AllowViewChat));
            server = new BoardHostServer(bridge, room, viewToken, editToken, options.ViewerHtml ?? (() => DefaultViewer));
            server.Start();
            transport = options.TransportOverride ?? BoardShareTransports.Create(options.Transport);
            linked.Token.ThrowIfCancellationRequested();
            Uri reached = await transport.StartAsync(server.Port, linked.Token).ConfigureAwait(false);
            string origin = reached.GetLeftPart(UriPartial.Authority);
            ViewLink = ShareLink.Create(origin, BoardId, viewToken, key);
            EditLink = editToken is null ? null : ShareLink.Create(origin, BoardId, editToken, key);
            PublicOrigin = new Uri(origin);
            lock (gate)
            {
                // stopped while the transport came up: never Live, and everything is taken down below
                if (stopRequested) throw new OperationCanceledException("The share was stopped while it started.");
                state = BoardShareState.Live;
            }
            log("[board] share live: " + ShareLink.ForLog(ViewLink.Web) + (EditLink is null ? "" : " · edit " + ShareLink.ForLog(EditLink.Web)));
            Announce(BoardShareState.Live, null);
        }
        catch (Exception e)
        {
            bool stopped;
            lock (gate) stopped = stopRequested;
            if (!stopped) log("[board] share did not start: " + e.GetType().Name);
            await ShutdownAsync().ConfigureAwait(false);
            if (!stopped) SetState(BoardShareState.Failed, Tr("보드 공유를 시작하지 못했습니다.", "Could not start sharing the board."));
            throw;
        }
    }

    /// Lets a waiting guest in (one who still owes the PIN is not).
    public bool ApprovePeer(string clientId) => room?.Approve(clientId) == true;

    public bool RejectPeer(string clientId) => room?.Reject(clientId) == true;

    /// Takes a guest out, admitted or waiting: their socket closes and nothing more reaches them.
    public bool RevokePeer(string clientId) => room?.Revoke(clientId) == true;

    /// The host's own ops, sealed and sent to every admitted guest (never a guest's own: the server relays those).
    internal void PublishOps(IReadOnlyList<BoardOp> ops)
    {
        if (!IsLive || server is not { } s || key is not { } k) return;
        foreach (byte[] envelope in BoardShareWire.SealOps(k, BoardId, ops)) Observe(s.BroadcastAsync(BoardHostProtocol.Op, envelope, CancellationToken.None));
    }

    internal void PublishChat(BoardChatMessage message)
    {
        if (!IsLive || server is not { } s || key is not { } k) return;
        Observe(s.BroadcastAsync(BoardHostProtocol.Chat, BoardShareWire.SealChat(k, BoardId, message), CancellationToken.None));
    }

    /// The host's own pointer (board coordinates) and its laser press while the laser is down, sealed as {x, y, laser}
    /// and sent to every admitted guest.
    public void PublishCursor(BoardPointer pointer)
    {
        if (!double.IsFinite(pointer.X) || !double.IsFinite(pointer.Y) || !IsLive || server is not { } s || key is not { } k) return;
        byte[] envelope = BoardCrypto.Seal(k, BoardHostFrameValidator.CursorJson(pointer), BoardShareWire.HostAad(BoardId, BoardHostProtocol.Cursor));
        Observe(s.BroadcastAsync(BoardHostProtocol.Cursor, envelope, CancellationToken.None));
    }

    /// The host's own soft lock on a markdown card, held until `leaseUntilUtcMs` (0 or a past time lets it go), sealed as
    /// { itemId, lease } and sent to every admitted guest.
    public void PublishLease(string itemId, long leaseUntilUtcMs)
    {
        if (string.IsNullOrEmpty(itemId) || !IsLive || server is not { } s || key is not { } k) return;
        var lease = new EditingLease { ActorId = manager.ActorId, Nickname = Tr("호스트", "Host"), LeaseUntilUtcMs = leaseUntilUtcMs };
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new { itemId, lease }, BoardJson.Line);
        Observe(s.BroadcastAsync(BoardHostProtocol.Lease, BoardCrypto.Seal(k, plain, BoardShareWire.HostAad(BoardId, BoardHostProtocol.Lease)), CancellationToken.None));
    }

    /// Stops the share (once): everyone is let go, the transport comes down. A start still on its way is canceled.
    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (stopRequested) return;
            stopRequested = true;
            if (state is BoardShareState.Stopped or BoardShareState.Failed) return; // never started, or its start cleaned up
            state = BoardShareState.Stopping;
        }
        Announce(BoardShareState.Stopping, null);
        try
        {
            await stopCts.CancelAsync().ConfigureAwait(false);
        }
        catch (AggregateException e)
        {
            Log.Error("board share stop", e.GetBaseException());
        }
        await ShutdownAsync().ConfigureAwait(false);
        log("[board] share stopped");
        SetState(BoardShareState.Stopped, null);
    }

    /// Takes down what is up; safe to call again (a start canceled by DisposeAsync and DisposeAsync both call it), each
    /// part taken by one caller only.
    private async Task ShutdownAsync()
    {
        if (room is { } r)
        {
            r.Changed -= OnRoom;
            r.Left -= OnRoom;
        }
        try
        {
            if (Interlocked.Exchange(ref server, null) is { } s) await s.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.Error("board share server", e);
        }
        try
        {
            if (Interlocked.Exchange(ref transport, null) is { } t)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await t.StopAsync(limit.Token).ConfigureAwait(false);
                await t.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            Log.Error("board share transport", e);
        }
        bridge?.ClearUploads();
        if (key is { } k) CryptographicOperations.ZeroMemory(k);
        if (room is { } stopped) manager.RaiseSharePeers(new BoardSharePeers(BoardId, stopped.ListClients()));
    }

    private void OnRoom(WaitingClient _)
    {
        if (room is { } r) manager.RaiseSharePeers(new BoardSharePeers(BoardId, r.ListClients()));
    }

    private void SetState(BoardShareState next, string? error)
    {
        lock (gate) state = next;
        Announce(next, error);
    }

    /// Tells the state, unless it moved on meanwhile (the later state tells itself): the popover never hears Live after
    /// Stopping.
    private void Announce(BoardShareState next, string? error)
    {
        lock (announceGate)
        {
            if (State != next) return;
            manager.RaiseShareStatus(new BoardShareStatus(BoardId, next, PublicOrigin?.GetLeftPart(UriPartial.Authority), error));
        }
    }

    private static void Observe(Task task)
    {
        if (task.IsCompletedSuccessfully) return;
        _ = task.ContinueWith(t => Log.Error("board share send", t.Exception!.GetBaseException()), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }
}
