using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Board.Host;

/// `--board-host`'s server on 127.0.0.1 (a tunnel makes it reachable): plain TcpListener HTTP/1.1 and RFC 6455 WebSockets,
/// nothing else. `GET /b/<boardId>` gives the static viewer page; `GET /ws?t=&nick=` joins the waiting room, and only once
/// the host approves does the participant get the sealed snapshot and the relayed envelopes; `GET|PUT /blob/<sha256>/<i>`
/// moves sealed chunks for approved participants (PUT for edit links only). No byte of the board reaches anyone
/// WaitingRoom.CanReceiveData does not let through, and the key never comes near it.
internal sealed class BoardHostServer : IAsyncDisposable
{
    public const int MaxHttpHeaderBytes = 16 * 1024;
    public const int MaxConnections = 96;
    public const string HostSender = "host";

    /// Uploads read and kept at one time.
    public const int MaxConcurrentPuts = 4;

    /// The largest envelope on the cursor channel ({x, y} sealed fits well under it).
    public const int MaxCursorEnvelopeBytes = 256;

    /// Cursor envelopes a participant may send per second; more are dropped without a word.
    public const int MaxCursorsPerSecond = 30;

    private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan ReceiveIdleTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan FragmentTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(1);

    private readonly IBoardHostBridge bridge;
    private readonly Func<string> viewerHtml;
    private readonly string viewToken;
    private readonly string? editToken;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim putGate = new(MaxConcurrentPuts, MaxConcurrentPuts); // uploads only: a slow PUT never holds up a GET
    private readonly ConcurrentDictionary<TcpClient, byte> connections = new();
    private readonly ConcurrentDictionary<string, Peer> peers = new(StringComparer.Ordinal);
    private Task? acceptLoop;
    private int state; // 0 made, 1 serving, 2 stopped

    /// `viewToken` opens view links, `editToken` (null: no edit links) edit links; `viewerHtml` gives the page.
    public BoardHostServer(IBoardHostBridge bridge, WaitingRoom room, string viewToken, string? editToken, Func<string> viewerHtml)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(viewerHtml);
        if (!ShareLink.IsId(bridge.BoardId)) throw new ArgumentException("Not a board id.", nameof(bridge));
        if (!ShareLink.IsToken(viewToken)) throw new ArgumentException("Not a role token.", nameof(viewToken));
        if (editToken is not null && (!ShareLink.IsToken(editToken) || string.Equals(editToken, viewToken, StringComparison.Ordinal)))
            throw new ArgumentException("Not a separate role token.", nameof(editToken));
        this.bridge = bridge;
        this.viewerHtml = viewerHtml;
        this.viewToken = viewToken;
        this.editToken = editToken;
        Room = room;
        Room.Changed += OnRoomChanged;
    }

    public WaitingRoom Room { get; }

    /// The port it listens on (after Start).
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// What a tunnel forwards to.
    public string LocalOrigin => "http://127.0.0.1:" + Port;

    public void Start()
    {
        if (Interlocked.CompareExchange(ref state, 1, 0) != 0) throw new InvalidOperationException("The board host was started already.");
        listener.Start();
        acceptLoop = Task.Run(AcceptLoopAsync);
    }

    /// Sends one envelope from the host's own board to every admitted participant.
    public Task BroadcastAsync(string channel, byte[] envelope, CancellationToken ct)
    {
        if (channel is not (BoardHostProtocol.Op or BoardHostProtocol.Lease or BoardHostProtocol.Review or BoardHostProtocol.Cursor or BoardHostProtocol.Snapshot or BoardHostProtocol.Chat))
            throw new ArgumentException("Not a channel.", nameof(channel));
        if (!BoardCrypto.IsEnvelope(envelope)) throw new ArgumentException("Not a sealed envelope.", nameof(envelope));
        ct.ThrowIfCancellationRequested();
        return RelayAsync(channel, envelope, HostSender, except: null);
    }

    /// Ends the share: everyone is revoked, every WebSocket is closed (and aborted after CloseTimeout), the listener stops.
    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref state, 2) == 2) return;
        Room.Changed -= OnRoomChanged;
        Room.RevokeAll(); // CanReceiveData is false for everyone from here: a send in flight sends nothing more
        listener.Stop();
        await Task.WhenAll(peers.Values.Select(p => CloseAsync(p, "share-stopped"))).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
        foreach (var client in connections.Keys) client.Dispose();
        if (acceptLoop is not null) await acceptLoop.ConfigureAwait(false);
        long deadline = Environment.TickCount64 + 2000;
        while (!connections.IsEmpty && Environment.TickCount64 < deadline) await Task.Delay(20).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        listener.Dispose();
        stop.Dispose();
        putGate.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }
            Room.SweepExpiredPending(DateTimeOffset.UtcNow);
            if (connections.Count >= MaxConnections || stop.IsCancellationRequested)
            {
                client.Dispose();
                continue;
            }
            connections[client] = 0;
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        bool upgraded = false;
        NetworkStream? stream = null;
        try
        {
            client.NoDelay = true;
            stream = client.GetStream();
            var wire = new HttpWire(stream);
            HttpRequestHead? head;
            int status;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
            {
                limit.CancelAfter(HeadTimeout);
                (head, status) = await wire.ReadHeadAsync(MaxHttpHeaderBytes, limit.Token).ConfigureAwait(false);
            }
            if (head is null)
            {
                if (status != 0) await HttpWire.WriteStatusAsync(stream, status, null, stop.Token).ConfigureAwait(false);
                return;
            }
            if (head.Path == "/ws")
            {
                upgraded = await WebSocketAsync(stream, wire, head).ConfigureAwait(false);
                return;
            }
            await RouteAsync(stream, wire, head).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException or WebSocketException or InvalidOperationException)
        {
            // the connection ended or the share stopped
        }
        catch (Exception e)
        {
            Log.Error("board-host", e);
        }
        finally
        {
            if (!upgraded) await LingerCloseAsync(client, stream).ConfigureAwait(false);
            connections.TryRemove(client, out _);
            client.Dispose();
        }
    }

    /// Lets the response reach the other side before the socket goes: closing with unread request bytes (a refused
    /// upload's body) would reset the connection and lose the response. Reads and drops at most one chunk's worth, briefly.
    private static async Task LingerCloseAsync(TcpClient client, NetworkStream? stream)
    {
        if (stream is null) return;
        try
        {
            client.Client.Shutdown(SocketShutdown.Send); // the stream, taken before, still reads (GetStream no longer would)
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var drop = new byte[64 * 1024];
            long total = 0;
            int n;
            while (total <= ChunkedBlob.MaxEnvelopeBytes + MaxHttpHeaderBytes
                && (n = await stream.ReadAsync(drop.AsMemory(), limit.Token).ConfigureAwait(false)) > 0) total += n;
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // gone already
        }
    }

    private async Task RouteAsync(NetworkStream stream, HttpWire wire, HttpRequestHead head)
    {
        var ct = stop.Token;
        if (head.Path.StartsWith("/b/", StringComparison.Ordinal))
        {
            if (head.Method != "GET") await HttpWire.WriteStatusAsync(stream, 405, "Allow: GET\r\n", ct).ConfigureAwait(false);
            else if (!string.Equals(head.Path[3..], bridge.BoardId, StringComparison.Ordinal)) await HttpWire.WriteStatusAsync(stream, 404, null, ct).ConfigureAwait(false);
            else await ViewerAsync(stream, ct).ConfigureAwait(false);
            return;
        }
        if (head.Path.StartsWith("/blob/", StringComparison.Ordinal))
        {
            await BlobAsync(stream, wire, head, ct).ConfigureAwait(false);
            return;
        }
        await HttpWire.WriteStatusAsync(stream, 404, null, ct).ConfigureAwait(false);
    }

    private async Task ViewerAsync(NetworkStream stream, CancellationToken ct)
    {
        string html;
        try
        {
            html = viewerHtml();
        }
        catch (Exception e)
        {
            Log.Error("board-host viewer", e);
            await HttpWire.WriteStatusAsync(stream, 500, null, ct).ConfigureAwait(false);
            return;
        }
        string nonce = NewNonce();
        await HttpWire.WriteResponseAsync(stream, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(WithNonce(html, nonce)),
            ViewerCsp(nonce), ct).ConfigureAwait(false);
    }

    /// 16 random bytes, base64url: a new one for every page served.
    internal static string NewNonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// The viewer page's policy: only the page's own scripts carrying this response's nonce run (no 'unsafe-inline', so
    /// nothing inline in a blob: page or an injected tag does); inline styles stay allowed.
    internal static string ViewerCsp(string nonce) =>
        $"Content-Security-Policy: default-src 'none'; script-src 'nonce-{nonce}'; connect-src 'self'; img-src 'self' blob: data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'none'\r\n";

    private static readonly Regex ScriptTag = new(@"<script\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex NonceAttribute = new(@"\s+nonce\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// `html` with this response's nonce on every `<script>` tag (any nonce it carried replaced).
    internal static string WithNonce(string html, string nonce) =>
        ScriptTag.Replace(html, tag => "<script nonce=\"" + nonce + "\"" + NonceAttribute.Replace(tag.Value, "")["<script".Length..]);

    // ---- blobs

    private async Task BlobAsync(NetworkStream stream, HttpWire wire, HttpRequestHead head, CancellationToken ct)
    {
        string[] parts = head.Path.Split('/'); // "", "blob", sha256, index
        if (head.Method is not ("GET" or "PUT"))
        {
            await HttpWire.WriteStatusAsync(stream, 405, "Allow: GET, PUT\r\n", ct).ConfigureAwait(false);
            return;
        }
        if (parts.Length != 4 || !ChunkedBlob.IsValidSha256(parts[2]) || !TryIndex(parts[3], out int index))
        {
            await HttpWire.WriteStatusAsync(stream, 404, null, ct).ConfigureAwait(false);
            return;
        }
        string sha = parts[2];
        bool write = head.Method == "PUT";
        string? clientId = head.QueryValue("cid");
        string? ticket = head.Header("X-Bloom-Ticket") ?? head.QueryValue("ticket");
        if (!MayUseBlobs(head.QueryValue("t"), clientId, ticket, write))
        {
            await HttpWire.WriteStatusAsync(stream, 403, null, ct).ConfigureAwait(false);
            return;
        }
        if (!write)
        {
            byte[]? chunk = ChunkedBlob.IsValidIndex(index) ? await bridge.ReadBlobChunkAsync(sha, index, ct).ConfigureAwait(false) : null;
            if (chunk is null) await HttpWire.WriteStatusAsync(stream, 404, null, ct).ConfigureAwait(false);
            else if (!MayUseBlobs(head.QueryValue("t"), clientId, ticket, false)) await HttpWire.WriteStatusAsync(stream, 403, null, ct).ConfigureAwait(false); // revoked meanwhile
            else await HttpWire.WriteResponseAsync(stream, 200, "application/octet-stream", chunk, null, ct).ConfigureAwait(false);
            return;
        }
        await putGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (head.Header("Expect") is { } expect && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            {
                await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }
            byte[]? body;
            int status;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(BodyTimeout);
                (body, status) = await wire.ReadBodyAsync(head, ChunkedBlob.MaxEnvelopeBytes, limit.Token).ConfigureAwait(false);
            }
            if (body is null)
            {
                await HttpWire.WriteStatusAsync(stream, status, null, ct).ConfigureAwait(false);
                return;
            }
            if (!BoardCrypto.IsEnvelope(body))
            {
                await HttpWire.WriteStatusAsync(stream, 400, null, ct).ConfigureAwait(false);
                return;
            }
            if (!MayUseBlobs(head.QueryValue("t"), clientId, ticket, true))
            {
                await HttpWire.WriteStatusAsync(stream, 403, null, ct).ConfigureAwait(false);
                return;
            }
            // the body is whole before the bridge takes the blob's own lock: a slow sender holds only its own PUT slot
            if (await bridge.WriteBlobChunkAsync(clientId!, sha, index, body, ct).ConfigureAwait(false))
                await HttpWire.WriteResponseAsync(stream, 204, null, ReadOnlyMemory<byte>.Empty, null, ct).ConfigureAwait(false);
            else await HttpWire.WriteStatusAsync(stream, 409, null, ct).ConfigureAwait(false);
        }
        finally
        {
            putGate.Release();
        }
    }

    /// Verifies token role matches an approved client and their unbroadcast secret BlobTicket.
    private bool MayUseBlobs(string? token, string? clientId, string? ticket, bool write)
    {
        var role = RoleOf(token);
        if (role is null || clientId is null) return false;
        if (write && role != ShareRole.Edit) return false;
        return Room.VerifyBlobTicket(clientId, ticket, role.Value);
    }

    private static bool TryIndex(string text, out int index)
    {
        index = -1;
        if (text.Length is 0 or > 3) return false;
        foreach (char c in text)
            if (!char.IsAsciiDigit(c)) return false;
        index = int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        return ChunkedBlob.IsValidUploadIndex(index); // a GET checks IsValidIndex itself
    }

    /// The role a token opens, compared in constant time against both; null for none.
    private ShareRole? RoleOf(string? token)
    {
        bool view = BoardCrypto.TokenEquals(token, viewToken);
        bool edit = editToken is not null && BoardCrypto.TokenEquals(token, editToken);
        return edit ? ShareRole.Edit : view ? ShareRole.View : null;
    }

    // ---- WebSockets

    /// Upgrades and serves one participant until they leave; false when the request was answered over HTTP instead.
    private async Task<bool> WebSocketAsync(NetworkStream stream, HttpWire wire, HttpRequestHead head)
    {
        var ct = stop.Token;
        if (head.Method != "GET")
        {
            await HttpWire.WriteStatusAsync(stream, 405, "Allow: GET\r\n", ct).ConfigureAwait(false);
            return false;
        }
        var role = RoleOf(head.QueryValue("t"));
        if (role is null)
        {
            await HttpWire.WriteStatusAsync(stream, 403, null, ct).ConfigureAwait(false);
            return false;
        }
        string? key = head.Header("Sec-WebSocket-Key");
        bool upgrade = head.Header("Upgrade") is { } up && up.Equals("websocket", StringComparison.OrdinalIgnoreCase)
            && head.Header("Connection") is { } conn && conn.Split(',').Any(t => t.Trim().Equals("upgrade", StringComparison.OrdinalIgnoreCase));
        if (!upgrade || head.Header("Sec-WebSocket-Version") != "13")
        {
            await HttpWire.WriteStatusAsync(stream, 426, "Upgrade: websocket\r\nSec-WebSocket-Version: 13\r\n", ct).ConfigureAwait(false);
            return false;
        }
        if (key is null || !IsWebSocketKey(key) || wire.Buffered > 0)
        {
            await HttpWire.WriteStatusAsync(stream, 400, null, ct).ConfigureAwait(false);
            return false;
        }
        string accept = AcceptKey(key);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);

        var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(20) });
        var client = Room.RegisterPending(head.QueryValue("nick"), role.Value);
        if (client is null)
        {
            using (socket)
            {
                using var limit = new CancellationTokenSource(CloseTimeout);
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "room-full", limit.Token).ConfigureAwait(false);
            }
            return true;
        }
        var peer = new Peer(client.ClientId, client.Nick, client.Role, socket);
        peers[peer.Id] = peer;
        var sendLoop = Task.Run(() => RunSendLoopAsync(peer));
        bool wasIn;
        try
        {
            // the room may have moved while the peer was not in `peers` yet (an open room approves at once)
            await ApplyStateAsync(peer, Room.Get(peer.Id)?.State ?? AdmissionState.Revoked).ConfigureAwait(false);
            await ReceiveLoopAsync(peer).ConfigureAwait(false);
        }
        finally
        {
            wasIn = Room.CanReceiveData(peer.Id);
            peers.TryRemove(peer.Id, out _);
            Room.Leave(peer.Id);
            peer.Outbound.Writer.TryComplete();
            Abort(peer);
            await sendLoop.ConfigureAwait(false);
            peer.Dispose();
        }
        if (wasIn) await BroadcastPresenceAsync().ConfigureAwait(false);
        return true;
    }

    /// RFC 6455's Sec-WebSocket-Accept for `key`. SHA-1 is what the RFC names for this handshake echo; it protects nothing.
    internal static string AcceptKey(string key)
    {
#pragma warning disable CA5350 // RFC 6455 handshake, not a security use
        return Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + WebSocketGuid)));
#pragma warning restore CA5350
    }

    private static bool IsWebSocketKey(string key)
    {
        if (key.Length != 24) return false;
        try
        {
            return Convert.FromBase64String(key).Length == 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private void OnRoomChanged(WaitingClient client)
    {
        if (peers.TryGetValue(client.ClientId, out var peer)) _ = Task.Run(() => ApplyStateAsync(peer, client.State));
    }

    private async Task ApplyStateAsync(Peer peer, AdmissionState admission)
    {
        switch (admission)
        {
            case AdmissionState.Approved:
                if (await WelcomeAsync(peer).ConfigureAwait(false)) await BroadcastPresenceAsync().ConfigureAwait(false);
                break;
            case AdmissionState.Rejected:
                await CloseAsync(peer, "rejected").ConfigureAwait(false);
                break;
            case AdmissionState.Revoked:
                await CloseAsync(peer, "revoked").ConfigureAwait(false);
                break;
            default:
                if (Interlocked.Exchange(ref peer.ToldWaiting, 1) == 0)
                    await SendAsync(peer, new HostFrame(BoardHostProtocol.Waiting, PinRequired: Room.HasPin), data: false).ConfigureAwait(false);
                break;
        }
    }

    /// The approved frame (with secret BlobTicket) and the snapshot, under the peer's send gate before marking Ready.
    /// Closes the socket if snapshot creation fails so a peer never enters Ready without a snapshot.
    private async Task<bool> WelcomeAsync(Peer peer)
    {
        if (Interlocked.Exchange(ref peer.WelcomeClaimed, 1) != 0) return false;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(peer.Gone.Token, stop.Token);
            limit.CancelAfter(SendTimeout);
            await peer.SendGate.WaitAsync(limit.Token).ConfigureAwait(false);
            try
            {
                if (!Room.CanReceiveData(peer.Id)) return false;
                byte[]? snapshot = null;
                try
                {
                    snapshot = await bridge.GetSnapshotAsync(limit.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Error("board-host snapshot", e);
                }
                if (!Room.CanReceiveData(peer.Id)) return false;
                if (snapshot is null || !BoardCrypto.IsEnvelope(snapshot))
                {
                    await SendLockedAsync(peer, BoardHostProtocol.Encode(new HostFrame(BoardHostProtocol.Error,
                        Channel: BoardHostProtocol.Snapshot, Reason: "snapshot-unavailable")), limit.Token).ConfigureAwait(false);
                    Abort(peer);
                    return false;
                }
                string? ticket = Room.Get(peer.Id)?.BlobTicket;
                await SendLockedAsync(peer, BoardHostProtocol.Encode(new HostFrame(BoardHostProtocol.Approved, ClientId: peer.Id,
                    Role: BoardHostProtocol.RoleName(peer.Role), BlobTicket: ticket)), limit.Token).ConfigureAwait(false);
                await SendLockedAsync(peer, BoardHostProtocol.Encode(BoardHostProtocol.Sealed(BoardHostProtocol.Snapshot, snapshot, HostSender)),
                    limit.Token).ConfigureAwait(false);
                peer.Ready = true;
                return true;
            }
            finally
            {
                peer.SendGate.Release();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            Abort(peer);
            return false;
        }
    }

    /// Tells a participant they are out and closes the socket; aborted when that takes longer than CloseTimeout.
    private async Task CloseAsync(Peer peer, string reason)
    {
        if (Interlocked.Exchange(ref peer.Closing, 1) != 0) return;
        try
        {
            using var limit = new CancellationTokenSource(CloseTimeout);
            await peer.SendGate.WaitAsync(limit.Token).ConfigureAwait(false);
            try
            {
                if (peer.Socket.State == WebSocketState.Open)
                {
                    await SendLockedAsync(peer, BoardHostProtocol.Encode(new HostFrame(BoardHostProtocol.Rejected, Reason: reason)), limit.Token).ConfigureAwait(false);
                    await peer.Socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, reason, limit.Token).ConfigureAwait(false);
                }
            }
            finally
            {
                peer.SendGate.Release();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            // aborted below either way
        }
        finally
        {
            Abort(peer);
        }
    }

    /// Drops the participant's connection at once (its receive loop ends and the TCP connection with it).
    private static void Abort(Peer peer)
    {
        try
        {
            peer.Socket.Abort();
            peer.Gone.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the connection ended already
        }
    }

    private async Task ReceiveLoopAsync(Peer peer)
    {
        var chunk = new byte[16 * 1024];
        using var message = new MemoryStream();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(peer.Gone.Token, stop.Token);
        var ct = linked.Token;
        while (peer.Socket.State == WebSocketState.Open)
        {
            message.SetLength(0);
            ValueWebSocketReceiveResult part;
            using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idleCts.CancelAfter(ReceiveIdleTimeout);
            try
            {
                part = await peer.Socket.ReceiveAsync(chunk.AsMemory(), idleCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                Abort(peer);
                return;
            }
            if (part.MessageType == WebSocketMessageType.Close) return;
            if (part.MessageType != WebSocketMessageType.Text)
            {
                await CloseAsync(peer, "text-frames-only").ConfigureAwait(false);
                return;
            }
            message.Write(chunk, 0, part.Count);
            if (message.Length > BoardHostProtocol.MaxInboundMessageBytes)
            {
                await CloseAsync(peer, "too-big").ConfigureAwait(false);
                return;
            }
            if (!part.EndOfMessage)
            {
                using var fragCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                fragCts.CancelAfter(FragmentTimeout);
                while (!part.EndOfMessage)
                {
                    try
                    {
                        part = await peer.Socket.ReceiveAsync(chunk.AsMemory(), fragCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        Abort(peer);
                        return;
                    }
                    if (part.MessageType == WebSocketMessageType.Close) return;
                    if (part.MessageType != WebSocketMessageType.Text)
                    {
                        await CloseAsync(peer, "text-frames-only").ConfigureAwait(false);
                        return;
                    }
                    message.Write(chunk, 0, part.Count);
                    if (message.Length > BoardHostProtocol.MaxInboundMessageBytes)
                    {
                        await CloseAsync(peer, "too-big").ConfigureAwait(false);
                        return;
                    }
                }
            }
            var frame = BoardHostProtocol.Decode(message.GetBuffer().AsSpan(0, (int)message.Length));
            if (frame is null) await SendError(peer, "bad-frame", null).ConfigureAwait(false);
            else await HandleFrameAsync(peer, frame, ct).ConfigureAwait(false);
        }
    }

    private async Task HandleFrameAsync(Peer peer, HostFrame frame, CancellationToken ct)
    {
        switch (frame.Type)
        {
            case BoardHostProtocol.Ping:
                await SendAsync(peer, new HostFrame(BoardHostProtocol.Ping), data: false).ConfigureAwait(false);
                return;
            case BoardHostProtocol.Hello:
                if (frame.Pin is null || !Room.HasPin) return;
                if (Interlocked.Increment(ref peer.PinAttemptCount) > WaitingRoom.MaxPinAttempts)
                {
                    await CloseAsync(peer, "rejected").ConfigureAwait(false);
                    return;
                }
                var result = Room.SubmitPin(peer.Id, frame.Pin);
                if (result == PinResult.Wrong) await SendError(peer, "pin-wrong", null).ConfigureAwait(false);
                else if (result == PinResult.Accepted && Room.Get(peer.Id)?.State == AdmissionState.Pending)
                    await SendAsync(peer, new HostFrame(BoardHostProtocol.Waiting, PinRequired: false), data: false).ConfigureAwait(false);
                // a lockout rejects the participant: Changed closes the socket
                return;
            case BoardHostProtocol.Ciphertext:
                break;
            default:
                await SendError(peer, "unexpected", null).ConfigureAwait(false);
                return;
        }
        if (!Room.CanReceiveData(peer.Id))
        {
            await SendError(peer, "not-approved", frame.Channel).ConfigureAwait(false);
            return;
        }
        if (frame.Channel is not { } channel || !BoardHostProtocol.MaySend(peer.Role, channel, bridge.AllowViewReview, bridge.AllowViewCursor, bridge.AllowViewChat))
        {
            await SendError(peer, "forbidden", frame.Channel).ConfigureAwait(false);
            return;
        }
        bool cursor = channel == BoardHostProtocol.Cursor;
        if (cursor && !peer.TakeCursorSlot(Environment.TickCount64)) return; // over MaxCursorsPerSecond: dropped, not an error
        byte[]? envelope = BoardHostProtocol.EnvelopeOf(frame, cursor ? MaxCursorEnvelopeBytes : BoardHostProtocol.MaxInboundEnvelopeBytes);
        if (envelope is null)
        {
            await SendError(peer, "bad-envelope", channel).ConfigureAwait(false);
            return;
        }
        // every channel goes through the bridge, and what is relayed is the bridge's cleaned envelope, never these bytes
        byte[]? relay;
        try
        {
            relay = await bridge.AcceptFrameAsync(peer.Id, peer.Role, channel, envelope, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Error("board-host frame", e);
            relay = null;
        }
        if (relay is null || !BoardCrypto.IsEnvelope(relay))
        {
            if (!cursor) await SendError(peer, "refused", channel).ConfigureAwait(false);
            return;
        }
        await RelayAsync(channel, relay, peer.Id, except: peer.Id).ConfigureAwait(false);
    }

    private Task SendError(Peer peer, string reason, string? channel) =>
        SendAsync(peer, new HostFrame(BoardHostProtocol.Error, Channel: channel, Reason: reason), data: false);

    /// Enqueues a data frame to every Ready, approved participant except `except` so slow peers cannot block others.
    private Task RelayAsync(string channel, byte[] envelope, string from, string? except)
    {
        byte[] frame = BoardHostProtocol.Encode(BoardHostProtocol.Sealed(channel, envelope, from));
        foreach (var peer in peers.Values)
            if (peer.Id != except) Enqueue(peer, frame, data: true);
        return Task.CompletedTask;
    }

    /// Who is here, to everyone admitted (ids, nicknames and roles only).
    private Task BroadcastPresenceAsync()
    {
        var here = peers.Values.Where(p => Room.CanReceiveData(p.Id))
            .Select(p => new PeerInfo(p.Id, p.Nick, BoardHostProtocol.RoleName(p.Role))).ToList();
        byte[] frame = BoardHostProtocol.Encode(new HostFrame(BoardHostProtocol.Hello, Peers: here));
        foreach (var peer in peers.Values) Enqueue(peer, frame, data: true);
        return Task.CompletedTask;
    }

    private void Enqueue(Peer peer, byte[] frame, bool data)
    {
        if (data && (!peer.Ready || !Room.CanReceiveData(peer.Id))) return;
        if (!peer.Outbound.Writer.TryWrite((frame, data))) Abort(peer);
    }

    private async Task RunSendLoopAsync(Peer peer)
    {
        try
        {
            await foreach (var (frame, data) in peer.Outbound.Reader.ReadAllAsync(peer.Gone.Token).ConfigureAwait(false))
                await SendAsync(peer, frame, data).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // peer gone
        }
    }

    private Task<bool> SendAsync(Peer peer, HostFrame frame, bool data) => SendAsync(peer, BoardHostProtocol.Encode(frame), data);

    /// Sends one frame. A data frame (anything about the board or who is on it) goes only to a Ready peer the room lets
    /// receive data, checked again under the send gate so a revoke in between wins.
    private async Task<bool> SendAsync(Peer peer, byte[] frame, bool data)
    {
        if (data && (!peer.Ready || !Room.CanReceiveData(peer.Id))) return false;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(peer.Gone.Token, stop.Token);
            limit.CancelAfter(SendTimeout);
            await peer.SendGate.WaitAsync(limit.Token).ConfigureAwait(false);
            try
            {
                if (data && !Room.CanReceiveData(peer.Id)) return false;
                if (peer.Socket.State != WebSocketState.Open) return false;
                await SendLockedAsync(peer, frame, limit.Token).ConfigureAwait(false);
                return true;
            }
            finally
            {
                peer.SendGate.Release();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            Abort(peer);
            return false;
        }
    }

    private static async Task SendLockedAsync(Peer peer, byte[] frame, CancellationToken ct) =>
        await peer.Socket.SendAsync(new ReadOnlyMemory<byte>(frame), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);

    /// One participant's connection.
    private sealed class Peer : IDisposable
    {
        public Peer(string id, string nick, ShareRole role, WebSocket socket)
        {
            Id = id;
            Nick = nick;
            Role = role;
            Socket = socket;
        }

        public string Id { get; }
        public string Nick { get; }
        public ShareRole Role { get; }
        public WebSocket Socket { get; }
        public SemaphoreSlim SendGate { get; } = new(1, 1);
        public CancellationTokenSource Gone { get; } = new();
        public Channel<(byte[] Frame, bool Data)> Outbound { get; } =
            Channel.CreateBounded<(byte[] Frame, bool Data)>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

        /// Welcomed (approved frame and snapshot sent under SendGate): relays may go to it.
        public volatile bool Ready;

        public int WelcomeClaimed;
        public int ToldWaiting;
        public int Closing;
        public int PinAttemptCount;

        // the cursor rate window; only the peer's own receive loop touches it
        private long cursorWindowStart;
        private int cursorsInWindow;

        /// Whether one more cursor fits in this second's MaxCursorsPerSecond.
        public bool TakeCursorSlot(long nowMs)
        {
            if (nowMs - cursorWindowStart >= 1000)
            {
                cursorWindowStart = nowMs;
                cursorsInWindow = 0;
            }
            return ++cursorsInWindow <= MaxCursorsPerSecond;
        }

        public void Dispose()
        {
            Outbound.Writer.TryComplete();
            try
            {
                Gone.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // disposed already
            }
            Socket.Dispose();
            Gone.Dispose();
            SendGate.Dispose();
        }
    }
}
