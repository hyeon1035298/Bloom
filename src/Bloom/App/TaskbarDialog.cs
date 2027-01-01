using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;

namespace Bloom.App;

/// A standalone usage page gets one chat at a time. Its permission is for one visit to one provider's
/// session on one connection, never just for a string that happens to occur in a session log.
internal sealed class TaskbarDialog(Func<bool> live, Func<string, string, TaskbarDialog.Target?> find, TaskbarDialog.Execute execute)
{
    internal delegate Task<string> Execute(string thread, RunCardMessage command, string operation, Func<bool> current, CancellationToken ct);
    internal sealed record Target(T3Threads.TaskbarBinding Binding, T3Agent.Server Server);
    private sealed record Visit(string Source, string Session, string Ticket, Target Destination);

    // Keep the final 20-second request inside the page's 60-second wait, even after a slow sign-in.
    private static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(35), StopWindow = TimeSpan.FromSeconds(10), PageBudget = TimeSpan.FromSeconds(55);

    private readonly string connection = Guid.NewGuid().ToString("N");
    private Visit? granted;
    private ulong last;
    private string? question;

    internal static TaskbarDialog For(TaskbarPage page) => new(page.Live, Find, Run);

    internal static Target? Find(string source, string session) =>
        T3Agent.Present && T3Agent.TaskbarServer() is { } server && T3Threads.TaskbarThread(source, session) is { } binding
            && T3Agent.Barred(binding.Thread) is null ? new Target(binding, server) : null;

    private static async Task<string> Run(string thread, RunCardMessage m, string operation, Func<bool> current, CancellationToken ct)
    {
        string session = m.Session!;
        switch (m.Kind)
        {
            case RunCardProtocol.Say:
                var sent = await T3Agent.SayTo(thread, m.Text ?? "", m.Picks, operation, ct, m.RequestId, stillCurrent: current);
                return RunCardProtocol.SaidLine(session, sent.Ok, sent.How);
            case RunCardProtocol.Stop:
                if (T3Threads.TaskbarRun(thread) is not { } run)
                    return RunCardProtocol.StoppedLine(session, false, "no-thread");
                var stopped = await T3Agent.StopThread(thread, ct, () => current() && T3Threads.TaskbarRun(thread) == run, run);
                return RunCardProtocol.StoppedLine(session, stopped.Ok, stopped.How);
            case RunCardProtocol.Question:
                if (await T3Agent.PendingOf(thread, ct, current) is { RequestId.Length: > 0, Questions.Count: > 0 } read && current())
                    return RunCardProtocol.QuestionLine(session, read.Questions.Select(q => q.Question).ToList(), read.RequestId);
                return RunCardProtocol.QuestionLine(session, null);
            default:
                throw new InvalidOperationException("unexpected taskbar command");
        }
    }

    private static string? Word(JsonElement o, string key) =>
        o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Number(string? text, out ulong n) =>
        ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0 && text == n.ToString(CultureInfo.InvariantCulture);

    /// Return false to close a malformed connection. The reader dispatches one line at a time, in issue order.
    internal async Task<bool> Handle(string line, Action<string> reply, CancellationToken ct)
    {
        long received = Stopwatch.GetTimestamp();
        if (RunCardProtocol.Parse(line) is not { Session: { Length: > 0 and <= 128 } session } m ||
            m.Kind is not (RunCardProtocol.Can or RunCardProtocol.Say or RunCardProtocol.Question or RunCardProtocol.Stop)) return false;
        using var doc = JsonDocument.Parse(line);
        var o = doc.RootElement;
        var source = Word(o, "source");
        var visit = Word(o, "visit");
        var id = Word(o, "id");
        if (source is not ("codex" or "claude") || !Number(visit, out _) || !Number(id, out ulong n) || n <= last) return false;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in o.EnumerateObject())
            if (!keys.Add(p.Name) || (p.Name is not ("source" or "session" or "visit" or "id" or "t") &&
                (m.Kind != RunCardProtocol.Say || p.Name is not ("text" or "requestId" or "picks")))) return false;
        last = n;
        void Send(string body, bool permission = false)
        {
            var message = JsonNode.Parse(body)!.AsObject();
            message["source"] = source;
            message["visit"] = visit;
            message["id"] = permission ? visit : id;
            if (!ct.IsCancellationRequested) reply(message.ToJsonString());
        }

        if (m.Kind == RunCardProtocol.Can)
        {
            if (visit != id) return false;
            question = null;
            granted = null;
            if (live() && find(source, session) is { } destination && live())
                granted = new Visit(source, session, visit!, destination);
            Send(RunCardProtocol.CanLine(session, granted is not null, granted is not null));
            return true;
        }

        if (granted is not { } target || target.Source != source || target.Session != session || target.Ticket != visit) return false;
        bool valid = true;
        bool Current() => valid = valid && !ct.IsCancellationRequested && live() && find(source, session) == target.Destination;
        if (!Current())
        {
            granted = null;
            question = null;
            if (m.Kind == RunCardProtocol.Say) Send(RunCardProtocol.SaidLine(session, false, "no-thread"));
            if (m.Kind == RunCardProtocol.Stop) Send(RunCardProtocol.StoppedLine(session, false, "no-thread"));
            Send(RunCardProtocol.CanLine(session, false, false), true);
            return true;
        }
        if (m.Kind == RunCardProtocol.Say &&
            ((keys.Contains("picks") && m.RequestId is null) || (m.RequestId is not null && m.RequestId != question)))
        {
            Send(RunCardProtocol.SaidLine(session, false, T3Agent.NewQuestion));
            return true;
        }

        TimeSpan window = m.Kind == RunCardProtocol.Stop ? StopWindow : SendWindow;
        bool Timely() => Stopwatch.GetElapsedTime(received) < window && Current();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        TimeSpan left = PageBudget - Stopwatch.GetElapsedTime(received);
        limit.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        string answer = await execute(target.Destination.Binding.Thread, m, connection + "-" + id, Timely, limit.Token);
        if (m.Kind == RunCardProtocol.Question)
        {
            if (!Current()) return false; // A pending question belongs only to the thread the user is still reading.
            question = JsonNode.Parse(answer)?["requestId"]?.GetValue<string>();
        }
        else if (m.Kind == RunCardProtocol.Say && m.RequestId is not null) question = null;
        Send(answer);
        if (!valid)
        {
            granted = null;
            question = null;
            Send(RunCardProtocol.CanLine(session, false, false), true);
        }
        return true;
    }
}
