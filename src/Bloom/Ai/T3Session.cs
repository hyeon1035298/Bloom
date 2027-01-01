using System;
using System.Collections.Generic;
using System.Diagnostics;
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
/// later ones go into it (t3_thread_send through T3Agent, which answers a question the thread waits on with them).
/// Stock T3's stream follows the reply. MCP reads confirm its state, and take over when there is no stream.
/// A question T3 asks (user_input) ends the
/// turn with the question written out; the next message goes back as its answer. Pictures go up through T3's upload path
/// (T3Chats.Files). 정지 and 세션 종료 interrupt the thread's turn. 빠른 AI's thread is archived in T3 when its turn ends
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

    /// How often a turn that has ended is read again for the files it changed.
    private const int ChangedReads = 5;

    /// T3 thread statuses a turn ends in that are no answer.
    private static readonly string[] FailedStatuses = { "failed", "error" };

    /// The chat switch is distinct from the connection shared with the add-ons.
    public static bool Wanted => Settings.Current.AiViaT3;

    /// The selected route must not depend on whether the CLI happens to be available when a chat opens.
    public static bool On => Wanted && Settings.Current.T3Link;

    /// Which of the two switches keeps T3 out of the AI chat; null while both are on.
    internal static string? OffReason => !Settings.Current.T3Link ? Tr("T3 Code 연결이 꺼져 있습니다.", "T3 Code connection is off.")
        : !Wanted ? Tr("‘AI 채팅에 T3 사용’이 꺼져 있습니다.", "“Use T3 Code for AI chat” is off.")
        : null;

    /// Why nothing was sent: the switch is off (a chat T3 ran before), or T3 isn't reached.
    internal static string OffNote => Tr("'AI 채팅에 T3 사용'이 꺼져 있어 보내지 않았습니다. 설정 > AI 채팅에서 켜거나 다른 모델을 고르세요.", "'Use T3 Code for AI chat' is off, so nothing was sent. Turn it on in Settings > AI Chat or pick another model.");

    internal static string UnreachedNote => Tr("T3에 연결할 수 없습니다. T3 Code가 실행 중인지, 설정 > AI 채팅에서 'T3 Code 연결'이 켜져 있는지 확인하세요.", "Could not reach T3. Make sure T3 Code is running and 'T3 Code Connection' is turned on in Settings > AI Chat.");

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
    private string previous = ""; // a question's prior text belongs to a different local answer
    private string? status;
    private AnswerWork? work; // what was said of the answer's tools so far (Worked)
    private volatile bool busy, stopping, submitted, disposed;
    private int stopSent;
    private volatile Task<T3Agent.Sent>? stopReply;
    private string? observedRun;

    /// Tests: a shorter wait between reads, and before a turn T3 never starts counts as not started.
    internal TimeSpan Poll { get; init; } = PollEvery;
    internal TimeSpan Grace { get; init; } = StartGrace;

    /// 빠른 AI: the thread is archived in T3 once the turn ends (set before each send).
    public bool ArchiveWhenDone { get; set; }
    public bool QuickQuestion => ArchiveWhenDone && answering;

    /// 세션 종료 while T3 answers: the chat ends the session with the turn (Chats.EndSession).
    public bool EndWhenDone { get; set; }

    public T3Session(string model, string effort, IT3Link link, Func<string> titleOf, Func<(string? ProjectId, T3Project? Project)> projectOf)
    {
        Model = model;
        Effort = effort;
        this.link = link;
        this.titleOf = titleOf;
        this.projectOf = projectOf;
    }

    public string Model { get; private set; }
    public bool ModelPicked { get; set; }
    public JsonArray? Choices { get; init; }
    public JsonArray? Applied { get; private set; }
    public event Action<string>? ModelConfirmed;
    public event Action<T3Page>? BeforeSend;
    public string? PreviousReply { get; set; }
    internal T3Launch FirstSend { get; init; } = new();
    internal string? LaunchBody { get; set; }
    public string? WaitingFor { get; set; } // a typed reply belongs to this question, never the one that replaces it
    public string? LastReply { get; private set; }
    public string Effort { get; }
    public string? SessionId => thread;
    public bool Busy => busy;
    /// T3 has the message and answers it, with no stop asked for.
    public bool Running => busy && submitted && !stopping;
    public bool Alive => !disposed;
    public DateTime LastUsed { get; private set; } = DateTime.UtcNow;

    public event Action<string>? SessionStarted;
    public event Action<string>? TextDelta;
    public event Action<string>? TextReplaced;
    public event Action<string?>? Status;
    public event Action<bool, string?>? TurnEnded;

    /// The answer being written as the mirror has it, when what was read, run or changed for it is another than before.
    public event Action<ChatMessage>? Worked;

    /// The files the last answer's turn changed, where T3 told of them only after its end.
    public event Action<ChangedFiles>? Changed;

    // never raised: T3 runs no process of Bloom's, gives its words in reads (TextDelta), and asks nothing Bloom answers
    // with a yes or no (full access; its questions come as text)
    public event Action<string>? AssistantText { add { } remove { } }
    public event Action<string>? Exited { add { } remove { } }
    public event Action<ToolAsk>? ToolAsked { add { } remove { } }
    public event Action<string>? ToolAskWithdrawn { add { } remove { } }

    /// The thread T3 keeps for the chat (`resume`), or none until the first send makes it. Nothing is asked of T3 here.
    public bool Start(string? resume, out string? error)
    {
        error = !Wanted ? OffNote : !On || !link.Present ? UnreachedNote : null;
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
        stopping = submitted = false;
        LastReply = null;
        stopReply = null;
        stopSent = 0;
        busy = true;
        LastUsed = DateTime.UtcNow;
        var pictures = images.ToList();
        var ct = life.Token;
        _ = Task.Run(() => Turn(text, pictures, ct));
        return true;
    }

    /// ■: T3 interrupts the thread's turn (the read sees it end); before the thread is made, the launch's answer is stopped.
    public void Interrupt()
    {
        if (!busy) return;
        stopping = true;
        StopSubmittedTurn();
    }

    /// While a file is being copied or the previous page read, T3 may be running somebody else's turn.
    private void StopSubmittedTurn()
    {
        if (stopping && submitted && thread is { } id && Interlocked.Exchange(ref stopSent, 1) == 0)
            stopReply = link.Stop(id, CancellationToken.None);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        life.Cancel(); // the reads stop; T3 runs its turn on, unless Interrupt came first (the window's T3 side shows it)
        life.Dispose();
    }

    // ── a turn ─────────────────────────────────────────────────────────────────────────────────

    private async Task Turn(string text, List<string> images, CancellationToken ct)
    {
        try
        {
            if (!On || !link.Present)
            {
                End(false, Wanted ? UnreachedNote : OffNote);
                return;
            }
            if (await Uploads(images, ct) is not { } attachments) return;
            if (stopping || !On)
            {
                T3Chats.DiscardVia(link, attachments);
                End(false, stopping ? AiErrors.Stopped : OffNote);
                return;
            }
            bool first = thread is null;
            if (thread is null)
            {
                if (!await Launch(text, attachments, images, ct)) return;
            }
            else if (!await SendTo(thread, text, attachments, ct)) return;
            submitted = true;
            StopSubmittedTurn(); // a stop may have arrived while T3 was accepting the request
            await Follow(first, ct);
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

    /// Keep attachments out of T3 until a destination is known and writable.
    private async Task<JsonArray?> Uploads(List<string> images, CancellationToken ct)
    {
        var attachments = new JsonArray();
        if (images.Count == 0) return attachments;
        if (WaitingFor is not null)
        {
            End(false, T3Chats.AnswerFirst);
            return null;
        }
        string? refusal = T3Threads.AntigravityModel(Model) ? T3Agent.ViewOnly :
            thread is { } existing ? link.AttachmentRefusal(existing) : AiModels.T3Parts(Model) is null ? T3Agent.Unchecked : null;
        if (refusal is not null)
        {
            End(false, Notices.SentNote(new T3Agent.Sent(false, refusal)));
            return null;
        }
        var (taken, rejected) = T3Chats.Sort(images.Select(p => (p, T3Chats.SizeOf(p))).ToList());
        string? why = rejected.Count > 0 ? rejected[0].Why : null;
        foreach (var a in why is null ? taken : [])
        {
            if (stopping || !On)
            {
                T3Chats.DiscardVia(link, attachments);
                End(false, stopping ? AiErrors.Stopped : OffNote);
                return null;
            }
            var (id, failed) = await T3Chats.UploadVia(link, a, ct, requireChat: true);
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
    private async Task<bool> Launch(string text, JsonArray attachments, List<string> images, CancellationToken ct)
    {
        if (AiModels.T3Parts(Model) is not { } model)
        {
            T3Chats.DiscardVia(link, attachments);
            End(false, Tr("먼저 모델을 선택하세요", "Select a model first"));
            return false;
        }
        var (projectId, project) = projectOf();
        var args = T3Chats.LaunchArgs(titleOf(), text, projectId, model.Instance, model.Model, project, FirstSend.Id,
            attachments.Count > 0 ? attachments : null, changes: Choices);
        Applied = T3Wire.Options(args["modelSelection"]?["options"]);
        var body = LaunchBody ?? text;
        LaunchBody = null;
        var got = await FirstSend.Send(link, args, body, images, () => !stopping && On, ct);
        if (got.Node is not { } node || T3Wire.Launched(node) is not { } id)
        {
            End(false, got.Why == "cancelled" ? stopping ? AiErrors.Stopped : OffNote
                : T3Chats.LaunchNote(got.Node is null ? got.Why : "failed"));
            return false;
        }
        thread = id;
        after = -1;
        mirror = new T3Mirror();
        shown = "";
        answering = false;
        SessionStarted?.Invoke(id);
        return true;
    }

    /// A later send into the thread: its state read first when the thread is from before this session, back out of the
    /// archive when 빠른 AI put it there, then the words (an answer, when T3 asked) or the pictures with them.
    private async Task<bool> SendTo(string id, string text, JsonArray attachments, CancellationToken ct)
    {
        if (resumed || BeforeSend is not null)
        {
            if (!await Prepare(id, ct))
            {
                T3Chats.DiscardVia(link, attachments);
                return false;
            }
            resumed = false;
        }
        if (archived && On && !stopping)
        {
            var back = await link.Act("t3_thread_organize", T3Chats.OrganizeArgs(id, "unarchive"), ct);
            if (back.Node is null) Log.Write("t3 session: unarchive " + back.Why); // the send says whether T3 still takes it
            archived = back.Node is null;
        }
        if (stopping || !On)
        {
            T3Chats.DiscardVia(link, attachments);
            End(false, stopping ? AiErrors.Stopped : OffNote);
            return false;
        }
        if (!answering)
        {
            // a new answer: read on from where the last one ended, its words given from the start
            if (mirror.Count > 0) after = Math.Max(after, mirror.Last ?? after);
            mirror = new T3Mirror();
            shown = "";
        }
        T3Agent.Sent sent;
        if (attachments.Count > 0)
        {
            if (await T3Chats.ReadQuestion(link, id, ct) is { } waiting)
            {
                T3Chats.DiscardVia(link, attachments);
                Ask(waiting);
                await EndTurn(false, T3Chats.AnswerFirst);
                return false;
            }
            if (stopping || !On)
            {
                T3Chats.DiscardVia(link, attachments);
                End(false, stopping ? AiErrors.Stopped : OffNote);
                return false;
            }
            var got = await link.Act("t3_thread_send_attachments", T3Chats.SendAttachmentsArgs(id, attachments, text), ct);
            sent = got.Node is null ? new(false, got.Why) : new(true, "started");
        }
        else sent = await link.Say(id, text, Guid.NewGuid().ToString(), WaitingFor, ct);
        if (sent.Ok || sent.How == "no-question") WaitingFor = null;
        if (!sent.Ok)
        {
            if (sent.How == "no-question") answering = false;
            T3Chats.DiscardVia(link, attachments);
            if (sent.How is T3Agent.NewQuestion or "no-question" && On && !stopping &&
                await T3Chats.ReadQuestion(link, id, ct) is { } replacement) Ask(replacement);
            await EndTurn(false, Notices.SentNote(sent));
            return false;
        }
        answering = sent.How == "answered";
        return true;
    }

    /// The newest page is also the boundary for the next reply. The server's model wins unless the user picked one.
    private async Task<bool> Prepare(string id, CancellationToken ct)
    {
        var got = await T3Read.Page(link, Lane(id), T3History.ReadArgs(id), ct, PreviousReply);
        if (got.Page is not { } page)
        {
            End(false, got.Why == "t3-off" ? UnreachedNote : ReadFailedNote);
            return false;
        }
        after = page.Items.Count > 0 ? page.Items.Max(i => i.Position) : -1;
        observedRun = page.Thread?.LatestRunId;
        // An add-on may already have answered the question while this chat was waiting.
        if (page.Thread is { Pending: 0 }) answering = false;
        archived = page.Thread?.Archived == true;
        if (!On || stopping)
        {
            End(false, stopping ? AiErrors.Stopped : !On ? OffNote : ReadFailedNote);
            return false;
        }
        if (ModelPicked && AiModels.T3Parts(Model) is { } model &&
            (Choices is { Count: > 0 } || page.Thread is not { } row || row.Instance != model.Instance || row.Model != model.Model))
        {
            JsonArray? held = null;
            if (Choices is { Count: > 0 })
            {
                // Re-read at send time; an option changed in T3 since the menu opened must survive.
                var read = await link.Act("t3_thread_configure", new JsonObject { ["threadId"] = id }, ct);
                if (read.Node is not { } node || T3Wire.Setup(node) is not { } setup || stopping || !On)
                {
                    End(false, stopping ? AiErrors.Stopped : !On ? OffNote : ReadFailedNote);
                    return false;
                }
                if (setup.Instance == model.Instance && setup.Model == model.Model) held = setup.Options;
            }
            Applied = T3Wire.Overlay(held, Choices);
            var set = await link.Act("t3_thread_configure", T3Chats.ConfigureArgs(id, model.Instance, model.Model, Applied), ct);
            if (set.Node is null)
            {
                End(false, T3Chats.ManageNote(new T3Agent.Sent(false, set.Why)));
                return false;
            }
        }
        BeforeSend?.Invoke(page);
        if (ModelPicked)
        {
            ModelPicked = false;
            ModelConfirmed?.Invoke(Model);
        }
        else AcceptModel(page.Thread);
        return true;
    }

    private void AcceptModel(T3Row? row)
    {
        if (row is not { Instance.Length: > 0, Model.Length: > 0 } || row.Id != thread) return;
        string model = AiModels.T3(row.Instance, row.Model);
        if (Model == model) return;
        Model = model;
        ModelConfirmed?.Invoke(model);
    }

    private static string ReadFailedNote => Tr("스레드를 읽지 못했습니다. 잠시 후 다시 시도하세요.", "Could not load the thread. Please try again shortly.");
    private static string TurnFailedNote => Tr("T3가 답을 끝내지 못했습니다", "T3 could not finish the reply");

    /// The read lane of this chat's thread: apart from the window's (a send never waits behind its reads).
    private static string Lane(string id) => "t3session:" + id;

    /// Only the read loop can fall back. It must never call Launch or SendTo, even if the stream drops mid-reply.
    private async Task Follow(bool first, CancellationToken ct)
    {
        string id = thread!;
        bool answer = answering, sawActive = false;
        int beforeAnswer = Math.Max(after, mirror.Last ?? -1);
        string? beforeRun = observedRun;
        previous = answer ? shown : "";
        answering = false;
        status = null;
        work = null;
        int failures = 0;
        Stopwatch? stopWait = null;
        Stopwatch? readWait = null;
        var began = DateTime.UtcNow;
        using var feed = link.Follow(id);
        bool streaming = feed is not null;
        bool more = false;
        var checkedAt = began;
        while (true)
        {
            // A stop can come hours into a turn. Give T3 time to confirm it, not a deadline on the reply itself.
            if (stopping && (stopWait ??= Stopwatch.StartNew()).Elapsed >= Grace)
            {
                LastReply = mirror.ReplyCursor(includePrompt: true);
                await EndTurn(false, Notices.StopNote(new T3Agent.Sent(false, "failed")));
                return;
            }
            if (streaming && !more && !stopping)
            {
                var wait = feed!.Connected && failures == 0 ? T3Feed.SafetyRead - (DateTime.UtcNow - checkedAt) : Poll;
                if (wait > TimeSpan.Zero)
                {
                    var batch = await feed.Next(wait, ct);
                    if (batch is null) streaming = false;
                    else if (batch.Length > 0 && mirror.TryAppend(batch))
                    {
                        ShowReply(true, answer, beforeAnswer);
                        continue;
                    }
                }
            }
            else if (!more) await Task.Delay(Poll, ct);
            checkedAt = DateTime.UtcNow;
            more = false;
            var got = await T3Read.Page(link, Lane(id), new JsonObject { ["threadId"] = id, ["view"] = "activity", ["afterPosition"] = after, ["limit"] = T3Chats.FollowItems, ["maxCharsPerItem"] = T3Chats.MaxChars, ["runLimit"] = 1 }, ct);
            if (got.Why == "busy" && (readWait ??= Stopwatch.StartNew()).Elapsed < Grace) continue;
            if (got.Why != "busy") readWait = null;
            var row = got.Page?.Thread;
            bool failed = row is not null && Array.IndexOf(FailedStatuses, row.Status) >= 0;
            bool newRun = first || sawActive || beforeRun is not null && row?.LatestRunId is { Length: > 0 } latest && latest != beforeRun;
            if (got.Page is not { RunMismatch: false } page)
            {
                if (++failures < MaxFailures) continue;
                // A failed run can have no output of its own, leaving the previous run's item at the tail.
                // Never import that stale item or assume the previous run's failure belongs to a new prompt.
                await EndTurn(false, failed && newRun ? TurnFailedNote : got.Why == "t3-off" ? UnreachedNote : ReadFailedNote);
                return;
            }
            failures = 0;
            observedRun = row?.LatestRunId ?? observedRun;
            AcceptModel(page.Thread);
            if (answer && page.Items.Any(i => i.Type == "user_message" && i.Position > beforeAnswer))
            {
                // Stock T3 wrote the selection as its own message. The reply that follows starts without the earlier preface.
                answer = false;
                previous = shown = "";
            }
            mirror.Take(page.Items);
            after = page.More && page.Next is { } next ? next : mirror.Count > 0 ? mirror.After() : after;
            bool active = page.Thread?.Active ?? true;
            sawActive |= active;
            bool replied = ShowReply(active, answer, beforeAnswer);
            more = page.More && page.Next is not null;
            if (more) continue;
            bool pending = page.Thread is { Pending: > 0, Status: "waiting" or "running" };
            if (pending && !stopping)
            {
                var asked = await T3Chats.ReadQuestion(link, id, ct);
                if (stopping) continue;
                if (asked is { } question)
                {
                    Ask(question);
                    await EndTurn(true, null);
                    return;
                }
                SetStatus(Tr("승인을 기다리는 중", "Waiting for approval")); // what T3 lists none of: an approval, given in T3
                continue;
            }
            string state = page.Thread?.Status ?? "";
            // Another client may have stopped this turn before our first read. A stale status alone isn't enough.
            bool stopped = T3Wire.StoppedStatus(state);
            bool terminal = (stopped || failed) && (newRun || page.Items.Any(i => i.Type == "user_message" && i.Position > beforeAnswer));
            // An idle read (even after a successful interrupt RPC) can precede the submitted turn. Only
            // the thread can confirm the stop. If completion won the race, keep the real answer.
            if (!active && !pending && (terminal || sawActive && !stopping || replied && (!answer || shown != previous)))
            {
                // taken before the end: the next message may start a turn of its own from then on
                var (run, last, unlisted) = (observedRun, mirror.Last ?? after, work is { Changed: null });
                if (stopped || failed)
                {
                    LastReply = mirror.ReplyCursor(includePrompt: true);
                    await EndTurn(false, stopped ? AiErrors.Stopped : TurnFailedNote);
                }
                else await EndTurn(true, null);
                feed?.Dispose();
                if (unlisted) await ReadChanged(id, run, last, ct);
                return;
            }
            if (stopping && stopReply is { IsCompletedSuccessfully: true, Result.Ok: false } refused)
            {
                LastReply = mirror.ReplyCursor(includePrompt: true);
                await EndTurn(false, Notices.StopNote(refused.Result));
                return;
            }
            if (!stopping && !sawActive && DateTime.UtcNow - began > Grace)
            {
                LastReply = mirror.ReplyCursor(includePrompt: true);
                await EndTurn(false, Tr("T3가 답을 시작하지 않았습니다. T3 Code에서 스레드를 확인하세요.", "T3 did not start replying. Check the thread in T3 Code."));
                return;
            }
        }
    }

    /// T3 lists what a turn changed a moment after its end: the thread is read on until it is there (from `last`, the
    /// ended turn `run`'s last item) or the next message goes. In a lane of its own, so that a send never finds its lane
    /// taken; what goes wrong here is only logged, the turn has ended.
    private async Task ReadChanged(string id, string? run, int last, CancellationToken ct)
    {
        try
        {
            for (int i = 0; i < ChangedReads; i++)
            {
                await Task.Delay(Poll, ct);
                if (busy || !On) return;
                var got = await T3Read.Page(link, Lane(id) + ":changed", new JsonObject { ["threadId"] = id, ["view"] = "activity", ["afterPosition"] = last, ["limit"] = T3Chats.FollowItems, ["maxCharsPerItem"] = T3Chats.MaxChars, ["runLimit"] = 1 }, ct);
                if (busy) return;
                if (got.Page?.Items.Find(item => item.Type == T3WorkCount.Checkpoint && (run is null || item.RunId is null || item.RunId == run)) is not { } listed) continue;
                if (ChangedFiles.Read(listed.Text, listed.Truncated) is { } files) Changed?.Invoke(files);
                return;
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            Log.Error("t3 session: changed files", e);
        }
    }

    private bool ShowReply(bool active, bool answer, int before)
    {
        var messages = mirror.Messages(active, before);
        int user = messages.FindLastIndex(m => m.Role == "user");
        // A question continues the previous answer; a new message must have reached T3 before its reply is shown.
        if (user < 0 && !answer) return false;
        var reply = messages.Skip(user + 1).LastOrDefault(m => m.Role == "assistant");
        if (reply is null) return false;
        Give(reply.Text, active ? reply.Status : null, !active);
        if (reply.Work != work)
        {
            work = reply.Work;
            Worked?.Invoke(reply);
        }
        return true;
    }

    /// Live changes can overlap a read. Only a final authoritative read may replace an already displayed prefix.
    private void Give(string text, string? now, bool final)
    {
        if (text.StartsWith(shown, StringComparison.Ordinal))
        {
            if (text.Length > shown.Length) TextDelta?.Invoke(text[shown.Length..]);
            shown = text;
        }
        else if (final && text.StartsWith(previous, StringComparison.Ordinal))
        {
            shown = text;
            TextReplaced?.Invoke(text[previous.Length..]);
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
    private void Ask(T3Question request)
    {
        WaitingFor = request.RequestId;
        answering = true;
        var sb = new StringBuilder(shown.Length > 0 ? "\n\n" : "");
        foreach (var q in request.Items)
        {
            sb.Append("**").Append(q.Text).Append("**\n");
            foreach (var c in q.Choices) sb.Append("- ").Append(c.Label).Append(c.Description.Length > 0 ? " (" + c.Description + ")" : "").Append('\n');
            sb.Append('\n');
        }
        sb.Append(Tr("다음 메시지가 이 질문의 답이 됩니다.", "Your next message will be sent as the answer to this question."));
        SetStatus(null);
        TextDelta?.Invoke(sb.ToString());
    }

    /// Only archive a finished quick answer. A pending question or a failed read still needs its thread, and one opened
    /// in T3 is being read there.
    private async Task EndTurn(bool ok, string? error)
    {
        if (ok) LastReply = mirror.ReplyCursor(answering);
        if (ok && !answering && ArchiveWhenDone && thread is { } id && !T3Threads.Opened(id) && !disposed && On)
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
