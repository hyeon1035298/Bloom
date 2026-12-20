using System;
using System.Buffers;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// Stock T3 orchestration protocol 2. This channel cannot send a message or answer a request. An unsupported
/// protocol, a dropped socket or a malformed update leaves the same MCP reads in charge of the conversation.
internal sealed class T3Stream
{
    private sealed record Reader(string Origin, string Token, DateTime Until);

    private readonly SemaphoreSlim signing = new(1, 1);
    private Reader? reader;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);
    private string? failedOrigin;
    private long retryAt;
    private static readonly HttpMessageInvoker client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false });
    private static readonly byte[] Ack = """{"_tag":"Ack","requestId":"1"}"""u8.ToArray();
    private static readonly byte[] Pong = """{"_tag":"Pong"}"""u8.ToArray();

    private async Task<Reader?> SignIn(string origin, CancellationToken ct, CancellationToken owner)
    {
        await signing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!T3Session.On || T3Agent.OriginOf() != origin) return null;
            if (reader is { } current && current.Origin == origin && current.Until > DateTime.UtcNow) return current;
            if (failedOrigin == origin && Environment.TickCount64 < retryAt) return null;
            try
            {
                string token = await T3Agent.IssueReader(ct).ConfigureAwait(false);
                failedOrigin = null;
                return reader = new Reader(origin, token, DateTime.UtcNow.AddMinutes(9));
            }
            catch when (!owner.IsCancellationRequested)
            {
                // A missing reader grant must not start another CLI for each listener in the queue.
                // Closing a chat is not an authentication failure. MCP reads continue either way.
                failedOrigin = origin;
                retryAt = Environment.TickCount64 + (long)RetryDelay.TotalMilliseconds;
                throw;
            }
        }
        finally { signing.Release(); }
    }

    internal async Task Listen(string thread, Action<T3Update> notify, CancellationToken ct)
    {
        if (!T3Session.On || T3Agent.OriginOf() is not { } origin) return;
        using var enabled = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void CheckEnabled()
        {
            if (T3Session.On) return;
            try { enabled.Cancel(); }
            catch (ObjectDisposedException) { } // a simultaneous save after the reader ended
        }
        Settings.Saved += CheckEnabled;
        Reader? session = null;
        try
        {
            using var start = CancellationTokenSource.CreateLinkedTokenSource(enabled.Token);
            start.CancelAfter(TimeSpan.FromSeconds(15));
            session = await SignIn(origin, start.Token, enabled.Token).ConfigureAwait(false);
            if (session is null || !T3Session.On) return;
            await Subscribe(session.Origin, session.Token, thread, notify, enabled.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or HttpRequestException or IOException or JsonException or InvalidOperationException or Win32Exception or OperationCanceledException or ArgumentException or TimeoutException)
        {
            // Never log a URL, header, response body or CLI output.
            if (!enabled.IsCancellationRequested)
            {
                if (session is not null) Interlocked.CompareExchange(ref reader, null, session);
                Log.Write("t3 stream: " + e.GetType().Name);
            }
        }
        finally { Settings.Saved -= CheckEnabled; }
    }

    internal static async Task Subscribe(string origin, string token, string thread, Action<T3Update> notify, CancellationToken ct)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var host) || !host.IsLoopback || host.Scheme is not ("http" or "https") || host.UserInfo.Length != 0) return;
        var url = new UriBuilder(host) { Scheme = host.Scheme == "https" ? "wss" : "ws", Path = "/ws", Query = "orchestrationProtocol=2" };
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(10);
        using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct);
        opening.CancelAfter(TimeSpan.FromSeconds(8));
        await socket.ConnectAsync(url.Uri, client, opening.Token).ConfigureAwait(false);
        var request = JsonSerializer.SerializeToUtf8Bytes(new
        {
            _tag = "Request",
            id = "1",
            tag = "orchestration.subscribeThread",
            headers = Array.Empty<string>(),
            payload = new { threadId = thread, acceptBoundedSnapshot = true, acceptTextDeltas = true },
        });
        await socket.SendAsync(request.AsMemory(), WebSocketMessageType.Text, true, opening.Token).ConfigureAwait(false);
        var buffer = new ArrayBufferWriter<byte>(8192);
        long sequence = -1;
        while (!ct.IsCancellationRequested)
        {
            buffer.ResetWrittenCount();
            ValueWebSocketReceiveResult read;
            do
            {
                read = await socket.ReceiveAsync(buffer.GetMemory(4096), sequence < 0 ? opening.Token : ct).ConfigureAwait(false);
                if (read.MessageType != WebSocketMessageType.Text || read.Count > ApiLimits.MaxBody - buffer.WrittenCount) return;
                buffer.Advance(read.Count);
            } while (!read.EndOfMessage);
            using var doc = JsonDocument.Parse(buffer.WrittenMemory);
            var frame = doc.RootElement;
            if (frame.ValueKind != JsonValueKind.Object) return;
            if (Text(frame, "_tag") == "Ping")
            {
                await socket.SendAsync(Pong.AsMemory(), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
                continue;
            }
            if (Text(frame, "_tag") != "Chunk" || Text(frame, "requestId") != "1" || !frame.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array) return;
            foreach (var change in values.EnumerateArray())
                if (!Take(change, thread, ref sequence, notify)) return;
            await socket.SendAsync(Ack.AsMemory(), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
    }

    private static string? Text(JsonElement item, string key) => item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

    /// Sequence numbers are environment-wide, not contiguous positions in this conversation. Never feed one to MCP.
    internal static bool Take(JsonElement change, string thread, ref long sequence, Action<T3Update> notify)
    {
        string? kind = Text(change, "kind");
        if (kind == "synchronized") return true;
        if (kind is not ("snapshot" or "event" or "text-delta")) return false;
        if (!change.TryGetProperty(kind == "snapshot" ? "snapshotSequence" : "sequence", out var number) ||
            number.ValueKind != JsonValueKind.Number || !number.TryGetInt64(out long next) || next < 0) return false;
        if (kind == "snapshot")
        {
            if (!change.TryGetProperty("projection", out var projection) || projection.ValueKind != JsonValueKind.Object ||
                !projection.TryGetProperty("thread", out var row) || Text(row, "id") != thread) return false;
            sequence = next;
            // A snapshot may be bounded or omit history. It must never replace a saved Bloom conversation.
            notify(T3Update.Refresh);
            return true;
        }
        if (sequence < 0) return false;
        if (next <= sequence) return true;
        sequence = next;
        if (kind == "event")
        {
            if (!change.TryGetProperty("event", out var e) || Text(e, "threadId") != thread) return false;
            string? type = Text(e, "type");
            if (type is "thread.metadata-updated" or "thread.model-selection-updated" or "thread.archived" or "thread.pinned" or "thread.unpinned" ||
                type == "run.updated" && e.TryGetProperty("payload", out var run) && Text(run, "status") is { } state && !T3Wire.ActiveStatus(state))
                notify(T3Update.Refresh);
            else if (type is "turn-item.updated" or "run.updated" or "run.created" or "runtime-request.updated")
                notify(T3Update.Activity);
            return true;
        }
        string? id = Text(change, "target") switch
        {
            "message" => Text(change, "mirrorItemId"),
            "turn-item" => Text(change, "id"),
            _ => null,
        };
        if (id is null || Text(change, "chunk") is not { } text || !change.TryGetProperty("offset", out var at) ||
            at.ValueKind != JsonValueKind.Number || !at.TryGetInt32(out int offset) || offset < 0 ||
            (change.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True))
            notify(T3Update.Activity);
        else notify(new T3Update(id, offset, text));
        return true;
    }
}
