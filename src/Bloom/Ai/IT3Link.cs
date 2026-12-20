using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.App;

namespace Bloom.Ai;

/// What the T3 side asks of T3: T3Agent (its switch, its sign-in), or a test's stand-in.
internal interface IT3Link
{
    bool Present { get; }
    /// Optional, read-only changes. A link without streams keeps the normal thread reads.
    T3Feed? Follow(string thread, bool settledOnly = false) => null;
    /// Check an existing destination before even preparing uploads. The write still checks again.
    string? AttachmentRefusal(string thread) => null;
    Task<T3Agent.Got> Look(string lane, string tool, JsonObject arguments, CancellationToken ct);
    Task<T3Agent.Got> Act(string tool, JsonObject arguments, CancellationToken ct);
    Task<T3Agent.Sent> Say(string thread, string text, string clientRequestId, string? requestId, CancellationToken ct);
    Task<T3Agent.Sent> Answer(string thread, IReadOnlyDictionary<string, string> given, string requestId, CancellationToken ct);
    Task<T3Agent.Sent> Stop(string thread, CancellationToken ct);
    Task<(string RequestId, List<(string Id, CardQuestion Question)> Questions)?> Pending(string thread, CancellationToken ct);

    /// A file's bytes to T3's upload path (T3Agent.Upload): "" taken, else why not. A stand-in that never reaches T3
    /// (the QA pictures') takes nothing.
    Task<string> Upload(string uploadPath, string path, long size, CancellationToken ct) => Task.FromResult("t3-off");
}
