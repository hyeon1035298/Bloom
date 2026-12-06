using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Lab;

/// A message the browser sent on its own (a page loaded, a script threw), for `SessionId`'s page or the browser itself.
internal readonly record struct CdpEvent(string Method, string? SessionId, JsonElement Params);

/// One Chrome DevTools Protocol connection: JSON messages over a WebSocket, each call answered by the message that carries
/// its id, everything else handed on as an event. Calls from several pages may be out at once.
internal sealed class CdpConnection : IDisposable
{
    private const int ReceiveChunk = 64 * 1024;
    private const int MaxMessage = 256 * 1024 * 1024; // a full-page screenshot is a few MB of base64; nothing sent is near this

    /// A call the browser does not answer by then fails; a page waiting on its own script keeps to its own limit inside.
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(120);

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonElement EmptyResult = JsonDocument.Parse("{}").RootElement;

    private sealed record Request(long Id, string Method, object? Params, string? SessionId);

    private readonly ClientWebSocket socket;
    private readonly SemaphoreSlim sendGate = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> pending = new();
    private readonly CancellationTokenSource stop = new();
    private long lastId;

    private CdpConnection(ClientWebSocket socket)
    {
        this.socket = socket;
        Closed = Task.Run(ReadLoop);
    }

    /// Raised on the connection's reading thread: a handler only notes the event and returns.
    public event Action<CdpEvent>? Event;

    /// Completes (never faults) when the connection ends: the browser closed it or went away.
    public Task Closed { get; }

    public static async Task<CdpConnection> Connect(Uri url, CancellationToken ct)
    {
        var socket = new ClientWebSocket();
        try
        {
            await socket.ConnectAsync(url, ct).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        return new CdpConnection(socket);
    }

    /// Calls `method` (on the page of `sessionId`, or on the browser when null) and gives back its `result`.
    public async Task<JsonElement> Send(string method, object? args, string? sessionId, CancellationToken ct)
    {
        long id = Interlocked.Increment(ref lastId);
        var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = answer;
        try
        {
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(new Request(id, method, args, sessionId), Wire);
            await sendGate.WaitAsync(ct).ConfigureAwait(false); // one send at a time on a WebSocket
            try
            {
                await socket.SendAsync(data, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
            }
            finally
            {
                sendGate.Release();
            }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(CallTimeout);
            using (limit.Token.Register(() => answer.TrySetCanceled(limit.Token)))
                return await answer.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new BrowserException(Tr("브라우저가 시간 안에 답하지 않았습니다.", "The browser did not answer in time.") + " (" + method + ")");
        }
        catch (WebSocketException e)
        {
            throw new BrowserException(Tr("브라우저와의 연결이 끊어졌습니다.", "The connection to the browser was lost.") + " (" + e.Message + ")");
        }
        finally
        {
            pending.TryRemove(id, out _);
        }
    }

    private async Task ReadLoop()
    {
        var chunk = new byte[ReceiveChunk];
        using var message = new MemoryStream();
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                message.SetLength(0);
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(chunk.AsMemory(), stop.Token).ConfigureAwait(false);
                    if (part.MessageType == WebSocketMessageType.Close) return;
                    message.Write(chunk, 0, part.Count);
                    if (message.Length > MaxMessage) return;
                } while (!part.EndOfMessage);
                Dispatch(message.GetBuffer().AsMemory(0, (int)message.Length));
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException or JsonException)
        {
            // the connection ended: what waits on it is let go below
        }
        finally
        {
            var gone = new BrowserException(Tr("브라우저가 닫혔습니다.", "The browser was closed."));
            foreach (var call in pending.Values) call.TrySetException(gone);
        }
    }

    private void Dispatch(ReadOnlyMemory<byte> json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("id", out var idValue))
        {
            if (!pending.TryRemove(idValue.GetInt64(), out var call)) return;
            if (root.TryGetProperty("error", out var error))
                call.TrySetException(new BrowserException(error.TryGetProperty("message", out var text) ? text.GetString() ?? "" : error.GetRawText()));
            else call.TrySetResult(root.TryGetProperty("result", out var result) ? result.Clone() : EmptyResult);
            return;
        }
        if (!root.TryGetProperty("method", out var method)) return;
        string? session = root.TryGetProperty("sessionId", out var s) ? s.GetString() : null;
        Event?.Invoke(new CdpEvent(method.GetString() ?? "", session, root.TryGetProperty("params", out var args) ? args.Clone() : EmptyResult));
    }

    public void Dispose()
    {
        stop.Cancel();
        socket.Abort();
        socket.Dispose();
    }
}
