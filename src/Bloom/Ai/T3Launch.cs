using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// One unconfirmed first send per chat. A timeout can mean T3 created the thread but its reply was lost.
/// Retry only on an explicit send, with the identical wire request (including its clock line and upload ids).
internal sealed class T3Launch
{
    private JsonObject? pending, identity;
    private string? id;
    public string Id => id ??= Guid.NewGuid().ToString();

    public async Task<T3Agent.Got> Send(IT3Link link, JsonObject args, string body, IReadOnlyList<string>? files,
        Func<bool> ready, CancellationToken ct)
    {
        var key = (JsonObject)args.DeepClone();
        key.Remove("clientRequestId");
        key["message"] = body;
        if (key["attachments"] is JsonArray uploads && files is not null)
        {
            // A retry makes new local copies and new upload ids. Compare the contents, not paths or sizes alone.
            try
            {
                for (int i = 0; i < uploads.Count; i++)
                {
                    await using var stream = new FileStream(files[i], FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
                    uploads[i]!["id"] = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                if (args["attachments"] is JsonArray unused) T3Chats.DiscardVia(link, unused);
                if (e is OperationCanceledException) throw;
                return new(null, "failed");
            }
        }
        // A stop, shutdown or route change during a large file read must still prevent the launch.
        if (ct.IsCancellationRequested || !ready())
        {
            if (args["attachments"] is JsonArray unused) T3Chats.DiscardVia(link, unused);
            ct.ThrowIfCancellationRequested();
            return new(null, "cancelled");
        }
        if (pending is not null && JsonNode.DeepEquals(identity, key))
        {
            if (args["attachments"] is JsonArray duplicate) T3Chats.DiscardVia(link, duplicate);
            args = pending;
        }
        else
        {
            if (pending?["attachments"] is JsonArray replaced) T3Chats.DiscardVia(link, replaced);
            if (pending is not null) args["clientRequestId"] = id = Guid.NewGuid().ToString();
            identity = key;
            pending = args;
        }
        var got = await link.Act("t3_thread_launch", args, ct);
        // Retain only an unresolved request, in memory. T3 also expires uploads abandoned with the chat.
        if (ReferenceEquals(pending, args) && got.Node is { } node && T3Wire.Launched(node) is not null)
        {
            pending = identity = null;
            id = null;
        }
        return got;
    }
}
