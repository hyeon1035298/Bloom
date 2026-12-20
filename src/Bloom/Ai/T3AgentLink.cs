using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.App;

namespace Bloom.Ai;

/// IT3Link through T3Agent (its switch, its sign-in), each call off the UI thread: the window's T3 side (T3Chats) and
/// the Bloom chats T3 runs (T3Session) ask T3 through it.
internal sealed class T3AgentLink : IT3Link
{
    public bool Present => T3Agent.Present;
    private readonly T3Stream stream = new();
    public T3Feed? Follow(string thread, bool settledOnly = false) => T3Session.On && Present ? new T3Feed(thread, stream.Listen, settledOnly) : null;
    public string? AttachmentRefusal(string thread) => T3Agent.Barred(thread);
    public Task<T3Agent.Got> Look(string lane, string tool, JsonObject arguments, CancellationToken ct) => Task.Run(() => T3Agent.Look(lane, tool, arguments, ct));
    public Task<T3Agent.Got> Act(string tool, JsonObject arguments, CancellationToken ct) => Task.Run(() => T3Agent.Act(tool, arguments, ct));
    public Task<T3Agent.Sent> Say(string thread, string text, string clientRequestId, string? requestId, CancellationToken ct) => Task.Run(() => T3Agent.SayTo(thread, text, null, clientRequestId, ct, requestId));
    public Task<T3Agent.Sent> Answer(string thread, IReadOnlyDictionary<string, string> given, string requestId, CancellationToken ct) => Task.Run(() => T3Agent.AnswerTo(thread, given, ct, requestId));
    public Task<T3Agent.Sent> Stop(string thread, CancellationToken ct) => Task.Run(() => T3Agent.StopThread(thread, ct));
    public Task<(string RequestId, List<(string Id, CardQuestion Question)> Questions)?> Pending(string thread, CancellationToken ct) => Task.Run(() => T3Agent.PendingOf(thread, ct));
    public Task<string> Upload(string uploadPath, string path, long size, CancellationToken ct) => Task.Run(() => T3Agent.Upload(uploadPath, path, size, ct));
}
