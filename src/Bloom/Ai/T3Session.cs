using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ai;

/// 설정 > AI 'AI 채팅에 T3 사용': a Bloom chat (the chat window's, or 빠른 AI's) whose turns T3 Code runs as one of its
/// threads, through T3's own agent tools (IT3Link, T3Agent's sign-in). The first send makes the thread
/// (t3_thread_launch, as the window's T3 side makes one: in the project last used, at full access, the user's decision),
/// later ones go into it (t3_thread_send through T3Agent, which answers a question the thread waits on with them). MCP
/// gives no stream of words, so the thread is read (t3_thread_read) every Poll while the turn runs and what T3 has written
/// since is given as TextDelta (the tool in use as Status) until its turn ends. A question T3 asks (user_input) ends the
/// turn with the question written out; the next message goes back as its answer. Pictures go up through T3's upload path
/// (T3Chats.Files). 정지 interrupts the thread's turn. 빠른 AI's thread is archived in T3 when its turn ends
/// (ArchiveWhenDone); the window's stays in T3's list, to go on with there. The session id is T3's thread id, so a later
/// session of the chat goes on in the same thread. With the switch off, or T3 not reached, nothing is sent anywhere:
/// the send ends with why (never Bloom's own CLIs instead). Events come on a worker thread.
internal sealed class T3Session : IChatSession
{
    /// How often a running turn is read: as the window's T3 side follows a thread it shows in front (T3Chats.Delay).
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(1);

    /// How long a sent message may wait for T3 to start on it before the turn ends as not started.
    internal static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(60);

    /// Reads in a row that may fail (T3 restarting, a sign-in again) before the turn ends as unreachable.
    internal const int MaxFailures = 5;

    /// T3 thread statuses a turn ends in that are no answer.
    private static readonly string[] FailedStatuses = { "failed", "error" };
    private static readonly string[] StoppedStatuses = { "interrupted", "cancelled", "canceled", "stopped" };

    /// The switch: new chats and 빠른 AI go to T3 (when T3Agent.Present too).
    public static bool Wanted => Settings.Current.AiViaT3;

    /// The switch on and T3 there to ask (its connection on, its command on this PC; it may not be running).
    public static bool On => Wanted && T3Agent.Present;

    /// Why nothing was sent: the switch is off (a chat T3 ran before), or T3 isn't reached.
    internal static string OffNote => Tr("'AI 채팅에 T3 사용'이 꺼져 있어 보내지 않았습니다. 설정 > AI에서 켜거나 다른 모델을 고르세요.", "'Use T3 Code for AI chat' is off, so nothing was sent. Turn it on in Settings > AI or pick another model.");

    internal static string UnreachedNote => Tr("T3에 연결할 수 없습니다. T3 Code가 켜져 있는지, 설정 > AI에서 'T3 Code 연결'이 켜져 있는지 확인하세요.", "Could not reach T3. Make sure T3 Code is running and 'T3 Code connection' is turned on in Settings > AI.");

    private readonly IT3Link link;
    private readonly Func<string> titleOf;
    private readonly Func<(string? ProjectId, T3Project? Project)> projectOf;
    private readonly CancellationTokenSource life = new();
    private volatile string? thread;
    private bool resumed; // a thread from before this session: read once before the first send (its model, archived, where it is)
    private bool archived; // this session archived the thread (빠른 AI): it comes back before the next send
    private bool answering; // the last turn ended on T3's question: the next send is its answer and the same answer goes on
    private int after = -1; // where the thread is read on from (t3_thread_read's afterPosition)
    private T3Mirror mirror = new();
    private string shown = ""; // T3's words of the answer given so far (TextDelta)
    private string? status;
    private volatile bool busy, stopping, disposed;

    /// Tests: a shorter wait between reads, and before a turn T3 never starts counts as not started.
    internal TimeSpan Poll { get; init; } = PollEvery;
    internal TimeSpan Grace { get; init; } = StartGrace;

    /// 빠른 AI: the thread is archived in T3 once the turn ends (set before each send).
    public bool ArchiveWhenDone { get; set; }

    public T3Session(string model, string effort, IT3Link link, Func<string> titleOf, Func<(string? ProjectId, T3Project? Project)> projectOf)
    {
        Model = model;
        Effort = effort;
        this.link = link;
        this.titleOf = titleOf;
        this.projectOf = projectOf;
    }

    public string Model { get; }
    public string Effort { get; }
    public string? SessionId => thread;
    public bool Busy => busy;
    public bool Alive => !disposed;
    public DateTime LastUsed { get; private set; } = DateTime.UtcNow;

    public event Action<string>? SessionStarted;
    public event Action<string>? TextDelta;
    public event Action<string?>? Status;
    public event Action<bool, string?>? TurnEnded;

    // never raised: T3 runs no process of Bloom's, gives its words in reads (TextDelta), and asks nothing Bloom answers
    // with a yes or no (full access; its questions come as text)
    public event Action<string>? AssistantText { add { } remove { } }
    public event Action<string>? Exited { add { } remove { } }
    public event Action<ToolAsk>? ToolAsked { add { } remove { } }
    public event Action<string>? ToolAskWithdrawn { add { } remove { } }

    /// The thread T3 keeps for the chat (`resume`), or none until the first send makes it. Nothing is asked of T3 here.
    public bool Start(string? resume, out string? error)
    {
        error = !Wanted ? OffNote : !link.Present ? UnreachedNote : null;
        if (error is not null) return false;
        thread = resume;
        resumed = resume is not null;
        return true;
    }

    /// Bloom asks nothing of its own here: T3 runs at full access, and T3's questions come as text (Follow).
    public void Answer(ToolAsk ask, bool allow) { }

    public bool Send(string text, IReadOnlyList<string> images)
    {
        if (disposed || busy) return false;
        busy = true;
        stopping = false;
        LastUsed = DateTime.UtcNow;
        var pictures = images.ToList();
        _ = Task.Run(() => Turn(text, pictures, life.Token));
        return true;
    }

    /// ■: T3 interrupts the thread's turn (the read sees it end); before the thread is made, the launch's answer is stopped.
    public void Interrupt()
    {
        if (!busy) return;
        stopping = true;
        if (thread is { } id) _ = link.Stop(id, CancellationToken.None);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        life.Cancel(); // the reads stop; T3 runs its turn on (the window's T3 side shows it)
        life.Dispose();
    }

    // ── a turn ─────────────────────────────────────────────────────────────────────────────────

    private async Task Turn(string text, List<string> images, CancellationToken ct)
    {
        try
        {
            if (!Wanted || !link.Present)
            {
                End(false, Wanted ? UnreachedNote : OffNote);
                return;
            }
            if (await Uploads(images, ct) is not { } attachments) return;
            if (stopping)
            {
                T3Chats.DiscardVia(link, attachments);
                End(false, AiErrors.Stopped);
                return;
            }
            if (thread is null)
            {
                if (!await Launch(text, attachments, ct)) return;
            }
            else if (!await SendTo(thread, text, attachments, ct)) return;
            await Follow(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // disposed: the chat ended the session and finished the answer itself
        }
        catch (Exception e)
        {
            Log.Error("t3 session", e);
            End(false, AiErrors.Failed);
        }
    }

    /// The pictures up to T3; null (the turn ended with why) when one doesn't go.
    private async Task<JsonArray?> Uploads(List<string> images, CancellationToken ct)
    {
        var attachments = new JsonArray();
        if (images.Count == 0) return attachments;
        var (taken, rejected) = T3Chats.Sort(images.Select(p => (p, T3Chats.SizeOf(p))).ToList());
        string? why = rejected.Count > 0 ? rejected[0].Why : null;
        foreach (var a in why is null ? taken : [])
        {
            var (id, failed) = await T3Chats.UploadVia(link, a, ct);
            if (id is null)
            {
                why = failed;
                break;
            }
            attachments.Add(T3Chats.AttachmentRef(a, id));
        }
        if (why is null) return attachments;
        T3Chats.DiscardVia(link, attachments);
        End(false, T3Chats.RejectNote(why));
        return null;
    }

    /// The first send: T3 makes the thread with it, and the chat keeps the thread as its session.
    private async Task<bool> Launch(string text, JsonArray attachments, CancellationToken ct)
    {
        if (AiModels.T3Parts(Model) is not { } model)
        {
            End(false, Tr("먼저 모델을 선택하세요", "Select a model first"));
            return false;
        }
        var (projectId, project) = projectOf();
        var args = T3Chats.LaunchArgs(titleOf(), text, projectId, model.Instance, model.Model, project, Guid.NewGuid().ToString(), attachments.Count > 0 ? attachments : null);
        var got = await link.Act("t3_thread_launch", args, ct);
        if (got.Node is not { } node || T3Wire.Launched(node) is not { } id)
        {
            T3Chats.DiscardVia(link, attachments);
            End(false, T3Chats.LaunchNote(got.Node is null ? got.Why : "failed"));
            return false;
        }
        thread = id;
        after = -1;
        mirror = new T3Mirror();
        shown = "";
        answering = false;
        SessionStarted?.Invoke(id);
        if (stopping) await link.Stop(id, CancellationToken.None); // ■ came while T3 made it
        return true;
    }

    /// A later send into the thread: its state read first when the thread is from before this session, back out of the
    /// archive when 빠른 AI put it there, then the words (an answer, when T3 asked) or the pictures with them.
    private async Task<bool> SendTo(string id, string text, JsonArray attachments, CancellationToken ct)
    {
        if (resumed)
        {
            if (!await Prepare(id, ct)) return false;
            resumed = false;
        }
        if (archived)
        {
            var back = await link.Act("t3_thread_organize", T3Chats.OrganizeArgs(id, "unarchive"), ct);
            if (back.Node is null) Log.Write("t3 session: unarchive " + back.Why); // the send says whether T3 still takes it
            archived = back.Node is null;
        }
        if (!answering)
        {
            // a new answer: read on from where the last one ended, its words given from the start
            if (mirror.Count > 0) after = mirror.Last ?? after;
            mirror = new T3Mirror();
            shown = "";
        }
        T3Agent.Sent sent;
        if (attachments.Count > 0)
        {
            var got = await link.Act("t3_thread_send_attachments", T3Chats.SendAttachmentsArgs(id, attachments, text), ct);
            sent = got.Node is null ? new(false, got.Why) : new(true, "started");
        }
        else sent = await link.Say(id, text, Guid.NewGuid().ToString(), ct);
        if (!sent.Ok)
        {
            T3Chats.DiscardVia(link, attachments);
            await EndTurn(false, Notices.SentNote(sent));
            return false;
        }
        // the words answered a question T3 waited on (asked in a session before this one too): no message of the user's
        // starts the answer, it goes on from where the thread is
        if (sent.How == "answered") answering = true;
        return true;
    }

    /// A thread from before: where its items end (the next answer is read from there), whether it is archived, and the
    /// model it runs on set to the session's when the chat picked another since.
    private async Task<bool> Prepare(string id, CancellationToken ct)
    {
        var got = await link.Look(Lane(id), "t3_thread_read", new JsonObject { ["threadId"] = id, ["view"] = "messages", ["limit"] = 1, ["maxCharsPerItem"] = 1, ["runLimit"] = 1 }, ct);
        if (got.Node is not { } node)
        {
            End(false, got.Why == "t3-off" ? UnreachedNote : ReadFailedNote);
            return false;
        }
        var page = T3Wire.Read(node);
        after = page.Items.Count > 0 ? page.Items.Max(i => i.Position) : -1;
        archived = page.Thread?.Archived == true;
        if (page.Thread is { } row && AiModels.T3Parts(Model) is { } model && (row.Instance != model.Instance || row.Model != model.Model))
        {
            var set = await link.Act("t3_thread_configure", T3Chats.ConfigureArgs(id, model.Instance, model.Model, null), ct);
            if (set.Node is null)
            {
                End(false, T3Chats.ManageNote(new T3Agent.Sent(false, set.Why)));
                return false;
            }
        }
        return true;
    }

    private static string ReadFailedNote => Tr("스레드를 읽지 못했습니다. 잠시 후 다시 시도하세요.", "Could not load the thread. Please try again shortly.");

    /// The read lane of this chat's thread: apart from the window's (a send never waits behind its reads).
    private static string Lane(string id) => "t3session:" + id;

    /// The turn read every Poll until T3 ends it: its words as they come, the tool in use as the status, a question as
    /// the turn's last words.
    private async Task Follow(CancellationToken ct)
    {
        string id = thread!;
        bool answer = answering, sawActive = false;
        answering = false;
        status = null;
        int failures = 0;
        var began = DateTime.UtcNow;
        while (true)
        {
            await Task.Delay(Poll, ct);
            var got = await link.Look(Lane(id), "t3_thread_read", new JsonObject { ["threadId"] = id, ["view"] = "activity", ["afterPosition"] = after, ["limit"] = T3Chats.FollowItems, ["maxCharsPerItem"] = T3Chats.MaxChars, ["runLimit"] = 1 }, ct);
            if (got.Why == "busy") continue;
            if (got.Node is not { } node)
            {
                if (++failures < MaxFailures) continue;
                await EndTurn(false, got.Why == "t3-off" ? UnreachedNote : ReadFailedNote);
                return;
            }
            failures = 0;
            var page = T3Wire.Read(node);
            mirror.Take(page.Items);
            after = page.More && page.Next is { } next ? next : mirror.Count > 0 ? mirror.After() : after;
            bool active = page.Thread?.Active ?? true;
            sawActive |= active;
            var messages = mirror.Messages(active);
            int user = messages.FindLastIndex(m => m.Role == "user");
            // a new answer is the one after the message sent; T3's answer to its own question goes on in the answer it asked in
            var reply = user >= 0 || answer ? messages.Skip(user + 1).LastOrDefault(m => m.Role == "assistant") : null;
            if (reply is not null) Give(reply.Text, active ? reply.Status : null);
            if (page.More) continue;
            if (page.Thread is { Pending: > 0, Status: "waiting" })
            {
                if (await link.Pending(id, ct) is { Questions.Count: > 0 } asked)
                {
                    Ask(asked.Questions.Select(q => q.Question).ToList());
                    answering = true;
                    await EndTurn(true, null);
                    return;
                }
                SetStatus(Tr("승인을 기다리는 중", "Waiting for approval")); // what T3 lists none of: an approval, given in T3
                continue;
            }
            if (!active && (sawActive || (!answer && user >= 0 && reply is not null)))
            {
                string state = page.Thread?.Status ?? "";
                if (Array.IndexOf(StoppedStatuses, state) >= 0 || stopping) await EndTurn(false, AiErrors.Stopped);
                else if (Array.IndexOf(FailedStatuses, state) >= 0) await EndTurn(false, Tr("T3가 답을 끝내지 못했습니다", "T3 could not finish the reply"));
                else await EndTurn(true, null);
                return;
            }
            if (!sawActive && DateTime.UtcNow - began > Grace)
            {
                await EndTurn(false, stopping ? AiErrors.Stopped : Tr("T3가 답을 시작하지 않았습니다. T3 Code에서 스레드를 확인하세요.", "T3 did not start replying. Check the thread in T3 Code."));
                return;
            }
        }
    }

    /// T3's words of the answer now: what is new since the last read given on (the chat only adds to an answer, so a
    /// rewritten start waits until it reads on again), and the status when it changed.
    private void Give(string text, string? now)
    {
        if (text.StartsWith(shown, StringComparison.Ordinal))
        {
            if (text.Length > shown.Length) TextDelta?.Invoke(text[shown.Length..]);
            shown = text;
        }
        SetStatus(now);
    }

    private void SetStatus(string? now)
    {
        if (now == status) return;
        status = now;
        Status?.Invoke(now);
    }

    /// T3's question written out in the answer (the chat has no box for a T3 question of its own), with what to do.
    private void Ask(List<CardQuestion> questions)
    {
        var sb = new StringBuilder(shown.Length > 0 ? "\n\n" : "");
        foreach (var q in questions)
        {
            sb.Append("**").Append(q.Text).Append("**\n");
            foreach (var c in q.Choices) sb.Append("- ").Append(c.Label).Append(c.Description.Length > 0 ? " (" + c.Description + ")" : "").Append('\n');
            sb.Append('\n');
        }
        sb.Append(Tr("다음 메시지가 이 질문의 답이 됩니다.", "Your next message will be sent as the answer to this question."));
        SetStatus(null);
        TextDelta?.Invoke(sb.ToString());
    }

    /// The turn over: 빠른 AI's thread archived in T3 first, then the chat told.
    private async Task EndTurn(bool ok, string? error)
    {
        if (ArchiveWhenDone && thread is { } id && !disposed)
        {
            var got = await link.Act("t3_thread_organize", T3Chats.OrganizeArgs(id, "archive"), CancellationToken.None);
            if (got.Node is not null) archived = true;
            else Log.Write("t3 session: archive " + got.Why);
        }
        End(ok, error);
    }

    private void End(bool ok, string? error)
    {
        status = null;
        busy = false;
        LastUsed = DateTime.UtcNow;
        TurnEnded?.Invoke(ok, error);
    }
}
