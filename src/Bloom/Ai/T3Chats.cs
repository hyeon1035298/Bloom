using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ai;

/// The AI chat window's T3 side: T3 Code's threads listed by project, one opened read as a Bloom chat and
/// followed while T3 runs it, words sent to it (into the running turn, or starting the next), its turn stopped, its
/// questions answered, and new threads made in a project T3 keeps. T3 runs everything; Bloom keeps nothing of it on
/// disk (the chats are ChatThreads with a T3Ref, never in Chats.Threads) and gives the threads none of Bloom's tools.
/// Every call goes through T3Agent, so 설정 > AI 'T3 Code 연결' off asks T3 nothing. An
/// Antigravity thread is view-only: read and shown, never sent to, stopped or answered, and no new one made on it. UI thread.
internal sealed partial class T3Chats
{
    /// The first page of a thread opened, the size of each page read after, and the longest text an item gives.
    internal const int OpenMessages = 30, FollowItems = 100, MaxChars = 20000;

    /// The threads the list asks for at once, and how many of each project it shows before 더 보기.
    internal const int ListLimit = 50, PerProject = 5;

    /// The list is read again when the window comes forward after this long.
    internal static readonly TimeSpan ListStale = TimeSpan.FromSeconds(10);

    private readonly Dispatcher ui;
    private readonly Action<ChatThread> updated;
    private readonly Dictionary<string, ChatThread> chats = new(); // by T3's thread id
    private readonly Dictionary<string, T3Mirror> mirrors = new();
    private readonly Dictionary<string, int> after = new(); // where each followed thread reads on from
    private readonly Dictionary<string, List<Echo>> echoes = new(); // what was sent and isn't in T3's items yet
    private readonly Dictionary<string, (string Text, List<string>? Files, string Note)> failed = new(); // the last send that didn't go
    private readonly CancellationTokenSource life = new();
    private DispatcherTimer? timer;
    private ChatThread? followed;
    private bool visible, front;
    private int failures;
    private DateTime listedAt, wokenAt;
    private bool shutdown;
    private bool owed; // a read of the followed thread found the lane busy: the read out now reads on when it ends
    private bool? listOwed; // a list read found its lane busy (true: for the next page): read when the one out ends
    private DispatcherTimer? wakeLater;

    /// Wakes come at most this often; one sooner is held until then.
    private static readonly TimeSpan WakeGap = TimeSpan.FromSeconds(2);

    /// What was sent (its words, the files sent with it), how many user messages T3 had then, and when.
    private sealed record Echo(string Text, int UsersBefore, DateTime At, List<string>? Files = null);

    public IT3Link Link { get; set; } = new T3AgentLink();

    /// A thread a Bloom chat runs in (AI 채팅에 T3 사용, T3Session): Chats lists it as that chat, so this list leaves it out.
    public Func<string, bool> Owned { get; set; } = _ => false;

    /// The threads listed (newest first), the projects T3 keeps, the cursor of the list's next page (null: no more), and
    /// how the last read of it went: "" read, "loading", "t3-off", "failed".
    public List<T3Row> Rows { get; private set; } = new();
    public List<T3Project> Projects { get; private set; } = new();
    public int? MoreCursor { get; private set; }
    public string ListState { get; private set; } = "";

    /// The words the list is narrowed to (t3_thread_list's titleContains); "" none.
    public string Query { get; private set; } = "";

    /// The projects whose list shows all its threads read (더 보기).
    public readonly HashSet<string> Unfolded = new();

    /// UI thread: the list or the projects changed.
    public event Action? ListChanged;

    /// UI thread: a line for the window to show about this chat (how a send went, a stop that didn't).
    public event Action<ChatThread, string>? Noted;

    public T3Chats(Dispatcher ui, Action<ChatThread> updated)
    {
        this.ui = ui;
        this.updated = updated;
    }

    /// T3 is there to talk to (the window shows its side).
    public bool Present => Link.Present;

    // ── the list ───────────────────────────────────────────────────────────────────────────────

    /// Reads the list again (and the projects, the first time or when asked): `query` narrows it by title; `more` reads
    /// the next page onto it.
    public async Task Refresh(string? query = null, bool more = false, bool projects = false)
    {
        if (shutdown) return;
        if (query is not null && query != Query)
        {
            Query = query;
            more = false;
        }
        var args = new JsonObject { ["allProjects"] = true, ["includeSubagents"] = false, ["limit"] = ListLimit };
        if (Query.Length > 0) args["titleContains"] = Query;
        if (more && MoreCursor is { } cursor) args["cursor"] = cursor;
        listedAt = DateTime.UtcNow;
        if (Rows.Count == 0)
        {
            ListState = "loading";
            ListChanged?.Invoke();
        }
        string asked = Query;
        bool folders = !projects && Projects.Count > 0 || await ReadProjects();
        if (shutdown) return;
        var got = await Link.Look("list", "t3_thread_list", args, life.Token);
        if (shutdown) return;
        if (got.Why == "busy")
        {
            listOwed = (listOwed ?? false) || more;
            return;
        }
        try
        {
            if (asked != Query) return; // typed on meanwhile: the read owed is of the words now
            if (!folders || got.Node is not { } node)
            {
                ListState = folders ? got.Why : "failed";
                Connection(false);
                ListChanged?.Invoke();
                return;
            }
            var (listed, next) = T3Wire.List(node);
            if (asked.Length == 0 && !more)
            {
                var project = RecentProject(listed, Projects);
                if (project is null && next is { } cursorAfter && Projects.Count > 0)
                {
                    if (!await FindOlderProject(cursorAfter) || shutdown || asked != Query) return;
                }
                else RememberRecent(project, listed);
            }
            var rows = listed.Where(r => !Owned(r.Id)).ToList(); // a Bloom chat's thread shows as that chat, not twice
            Rows = more ? Rows.Concat(rows.Where(r => Rows.All(x => x.Id != r.Id))).ToList() : rows;
            MoreCursor = next;
            ListState = "";
            Connection(true);
            foreach (var row in rows)
                if (chats.TryGetValue(row.Id, out var t))
                {
                    string was = t.T3?.Status ?? "";
                    Mark(t, row);
                    // a turn of the followed thread began or ended out of sight of its reads: read it now
                    if (ReferenceEquals(t, followed) && visible && t.T3!.Status != was) _ = Tick();
                }
            ListChanged?.Invoke();
        }
        finally
        {
            if (asked != Query) listOwed ??= false;
            if (listOwed is { } again && !shutdown)
            {
                listOwed = null;
                _ = Refresh(more: again);
            }
        }
    }

    private Task<bool>? readingProjects;

    private Task<bool> ReadProjects()
    {
        if (readingProjects is not { IsCompleted: false }) readingProjects = ReadAllProjects();
        return readingProjects;
    }

    private async Task<bool> ReadAllProjects()
    {
        var all = new List<T3Project>();
        int? cursor = null;
        do
        {
            var args = new JsonObject { ["limit"] = 100 };
            if (cursor.HasValue) args["cursor"] = cursor.Value;
            var got = await Link.Look("projects", "t3_project_list", args, life.Token);
            if (shutdown || got.Node is not JsonObject node || node["projects"] is not JsonArray) return false;
            var (page, next) = T3Wire.Projects(node);
            all.AddRange(page);
            if (next <= cursor) break;
            cursor = next;
        } while (cursor.HasValue);
        Projects = all;
        return true;
    }

    /// The window came forward: the list is read again when it is older than ListStale.
    public void Forward()
    {
        if (DateTime.UtcNow - listedAt > ListStale) _ = Refresh();
    }

    /// The list's threads by project, in the order of each project's newest thread, the ones T3 pins first in each (else
    /// newest first, as listed); a thread of no project (scratch) under "폴더 없이", one of a project T3 no longer lists
    /// under its id. An archived one is left out.
    internal static List<(string? ProjectId, string Title, List<T3Row> Rows)> Groups(IEnumerable<T3Row> rows, IReadOnlyList<T3Project> projects)
    {
        var groups = new List<(string? ProjectId, string Title, List<T3Row> Rows)>();
        foreach (var row in rows)
        {
            if (row.Archived) continue;
            int at = groups.FindIndex(g => g.ProjectId == row.ProjectId);
            if (at < 0)
            {
                string title = row.ProjectId is null ? Tr("폴더 없이", "No folder") : projects.FirstOrDefault(p => p.Id == row.ProjectId)?.Title ?? Tr("다른 폴더", "Other Folders");
                groups.Add((row.ProjectId, title, new List<T3Row>()));
                at = groups.Count - 1;
            }
            groups[at].Rows.Add(row);
        }
        foreach (var g in groups)
        {
            // a stable split: each part keeps the list's order
            var pinned = g.Rows.Where(r => r.Pinned).ToList();
            if (pinned.Count == 0 || pinned.Count == g.Rows.Count) continue;
            var rest = g.Rows.Where(r => !r.Pinned).ToList();
            g.Rows.Clear();
            g.Rows.AddRange(pinned);
            g.Rows.AddRange(rest);
        }
        return groups;
    }

    // ── a thread opened ───────────────────────────────────────────────────────────────────────

    /// The chat of a listed thread (the same one each time it is opened).
    public ChatThread Chat(T3Row row)
    {
        said.Remove(row.Id); // the chat follows it from here on and has the newer words
        if (!chats.TryGetValue(row.Id, out var t))
        {
            t = new ChatThread { Id = "t3:" + row.Id, T3 = new T3Ref { ThreadId = row.Id, ProjectId = row.ProjectId } };
            chats[row.Id] = t;
        }
        Mark(t, row);
        return t;
    }

    /// The chat of a thread opened before; null when it was not.
    internal ChatThread? Opened(string id) => chats.GetValueOrDefault(id);

    /// A new T3 chat, not made in T3 until its first message: in the project last used (or scratch), on the model that
    /// project starts with, else the one last picked, else that of the newest thread.
    public ChatThread Draft()
    {
        string? project = BloomChatProject().ProjectId;
        var t = new ChatThread { Id = "t3:new:" + Guid.NewGuid().ToString("N")[..12], Title = Tr("새 T3 스레드", "New T3 Thread"), T3 = new T3Ref { ProjectId = project, Scratch = project is null } };
        t.Model = ModelFor(t) ?? "t3:";
        return t;
    }

    /// Settings.T3Project's value for 폴더 없이.
    internal const string ScratchKey = "scratch";

    /// A new chat's project picked (null: 폴더 없이); its model follows the project's own unless one was picked here.
    public void Pick(ChatThread t, string? project)
    {
        if (!IsDraft(t)) return;
        if (t.T3 is { } r)
        {
            string? before = ModelFor(t);
            r.ProjectId = project;
            r.Scratch = project is null;
            if (!t.T3ModelPicked && (t.Model == before || AiModels.T3Parts(t.Model) is null)) t.Model = ModelFor(t) ?? t.Model;
        }
        t.T3ProjectKey = project ?? ScratchKey;
        Settings.Current.T3Project = project ?? ScratchKey;
        Settings.Save();
        updated(t);
    }

    /// The model a new thread in `t`'s project starts with: the project's own → the one last picked → the newest thread's;
    /// never an Antigravity one (a new thread is never made on it).
    internal string? ModelFor(ChatThread t) => DefaultModel(Projects.FirstOrDefault(p => p.Id == t.T3?.ProjectId), Settings.Current.T3Pick, Rows);

    internal static string? DefaultModel(T3Project? project, string? pick, IEnumerable<T3Row> recent)
    {
        if (project is { Instance: { Length: > 0 } i, Model: { Length: > 0 } m } && !T3Threads.AntigravityInstance(i)) return AiModels.T3(i, m);
        if (pick is not null && AiModels.T3Parts(pick) is not null && !T3Threads.AntigravityModel(pick)) return pick;
        return recent.FirstOrDefault(r => r.Instance.Length > 0 && r.Model.Length > 0 && !T3Threads.AntigravityInstance(r.Instance)) is { } row ? AiModels.T3(row.Instance, row.Model) : null;
    }

    /// Only models T3 currently advertises may be offered. A project or a previous chat can suggest a
    /// selection within this list, but it must not put an old, hidden or disabled model back in the menu.
    public List<string> Models() => (Catalog?.Providers ?? []).Where(p => p.Selectable)
        .SelectMany(p => p.Models.Select(m => AiModels.T3(p.Instance, m.Id))).Distinct().ToList();

    public string ModelLabel(string id) => AiModels.T3Parts(id) is { } p
        ? Catalog?.Find(p.Instance, p.Model)?.Name ?? T3CatalogModel.DisplayName(p.Model)
        : AiModels.Name(id);

    /// The model picked for a new chat; also the one the next new chat starts with when its project has none.
    public void SetModel(ChatThread t, string model)
    {
        if (t.T3 is not { ThreadId: null } || !CanPick(model)) return;
        if (t.Model != model)
        {
            t.T3.Options = null;
            t.T3.Effort = null;
        }
        t.T3ModelPicked = true;
        t.Model = model;
        Settings.Current.T3Pick = model;
        Settings.Save();
        updated(t);
    }

    private void Mark(ChatThread t, T3Row row)
    {
        t.Title = row.Title.Length > 0 ? row.Title : Tr("제목 없는 스레드", "Untitled thread");
        if (row.Instance.Length > 0 && row.Model.Length > 0 && t.Model != AiModels.T3(row.Instance, row.Model))
        {
            t.Model = AiModels.T3(row.Instance, row.Model);
            if (t.T3 is { } changed)
            {
                changed.Options = null;
                changed.Effort = null;
            }
        }
        t.Updated = new DateTimeOffset(DateTime.SpecifyKind(row.Updated, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        if (t.T3 is { } r)
        {
            r.ProjectId = row.ProjectId;
            r.Settled = row.Settled;
            r.Pinned = row.Pinned;
            r.Status = row.Status;
            if (row.Instance.Length > 0) r.ViewOnly = T3Threads.AntigravityInstance(row.Instance);
            if (row.Pending > 0) r.Pending = row.Pending;
        }
    }

    /// The window shows `t` (null: a Bloom chat, or nothing). Follow visible changes; without the stream, poll an
    /// active turn every second in front or three in the background. A hidden window owns no subscription.
    public void Watch(ChatThread? t, bool visible, bool front)
    {
        if (shutdown) return;
        bool moved = !ReferenceEquals(t, followed), shown = visible && !this.visible;
        followed = t?.T3?.ThreadId is not null ? t : null;
        this.visible = visible;
        this.front = front;
        WatchFeed();
        if (moved) failures = 0;
        // read when it is new here, when the window comes back to it, and when the window shows again: a turn may have
        // begun or ended while nothing read it
        if (followed is { } f && visible && (moved || shown || !mirrors.ContainsKey(f.T3!.ThreadId!))) _ = Tick();
        else Schedule();
    }

    /// How long until the followed thread is read again: null = not until something wakes it (it is idle, or the
    /// window is hidden). A failed read waits 5 s, then longer up to 15 s.
    internal static TimeSpan? Delay(bool active, bool pending, bool visible, bool front, int failures)
    {
        if (!visible) return null;
        if (failures > 0) return TimeSpan.FromSeconds(Math.Min(15, 5 * (1 << Math.Min(failures - 1, 2))));
        if (!active) return null;
        return front && !pending ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(3);
    }

    private void Schedule()
    {
        timer?.Stop();
        if (shutdown || followed?.T3 is not { } r) return;
        if (Delay(r.Active || Echoing(r.ThreadId!), r.Pending > 0, visible, front, failures) is not { } wait) return;
        if (readers.GetValueOrDefault(followed)?.Connected == true && failures == 0) wait = T3Feed.SafetyRead;
        timer ??= NewTimer();
        timer.Interval = wait;
        timer.Start();
    }

    private DispatcherTimer NewTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, ui);
        t.Tick += (_, _) =>
        {
            t.Stop();
            _ = Tick();
        };
        return t;
    }

    private DispatcherTimer NewWakeLater()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, ui);
        t.Tick += (_, _) =>
        {
            t.Stop();
            Wake();
        };
        return t;
    }

    private bool Echoing(string thread) => echoes.TryGetValue(thread, out var list) && list.Count > 0;

    /// Something about T3's sessions changed (Notices saw a turn start or end): the followed thread is read now, and
    /// the list when it shows. At most once every two seconds: one sooner is held until then, not dropped.
    public void Wake()
    {
        if (shutdown) return;
        var since = DateTime.UtcNow - wokenAt;
        if (since < WakeGap)
        {
            wakeLater ??= NewWakeLater();
            if (!wakeLater.IsEnabled)
            {
                wakeLater.Interval = WakeGap - since;
                wakeLater.Start();
            }
            return;
        }
        wokenAt = DateTime.UtcNow;
        if (followed is not null && visible) _ = Tick();
        else if (Source is { SessionId: { } id } t && readers.GetValueOrDefault(t) is null) _ = CatchUp(t, id);
        if (visible && listedAt != default) _ = Refresh();
    }

    /// One read of the followed thread: its first page when it is new here, else what T3 wrote since (and the question
    /// it waits on).
    private async Task Tick()
    {
        if (shutdown || followed is not { T3.ThreadId: { } id } t) return;
        bool opening = !mirrors.TryGetValue(id, out var mirror);
        var args = opening
            ? new JsonObject { ["threadId"] = id, ["view"] = "messages", ["limit"] = OpenMessages, ["maxCharsPerItem"] = MaxChars, ["runLimit"] = 1 }
            : new JsonObject { ["threadId"] = id, ["view"] = "activity", ["afterPosition"] = after.GetValueOrDefault(id, -1), ["limit"] = FollowItems, ["maxCharsPerItem"] = MaxChars, ["runLimit"] = 1 };
        var got = await T3Read.Page(Link, "follow", args, life.Token);
        if (shutdown) return;
        if (followed != t)
        {
            Next(false);
            return;
        }
        if (got.Why == "busy")
        {
            owed = true; // the read before is still out (maybe of another thread): it reads on for this one when it ends
            return;
        }
        if (got.Page is not { } page)
        {
            if (got.Why == "t3-off") Connection(false);
            failures++;
            if (opening && t.Messages.Count == 0)
            {
                t.Messages.Add(new ChatMessage { Role = "assistant", Error = true, Text = got.Why == "t3-off" ? Tr("T3에 연결할 수 없습니다. T3 Code가 실행 중인지, 설정 > AI 채팅에서 'T3 Code 연결'이 켜져 있는지 확인하세요.", "Could not reach T3. Make sure T3 Code is running and 'T3 Code Connection' is turned on in Settings > AI Chat.") : Tr("스레드를 읽지 못했습니다. 잠시 후 다시 시도하세요.", "Could not load the thread. Please try again shortly.") });
                updated(t);
            }
            Next(false);
            return;
        }
        failures = 0;
        Connection(true);
        if (mirror is null)
        {
            mirrors[id] = mirror = new T3Mirror();
            t.Messages.Clear();
            _ = ReadSetup(t); // the level it runs with, for the model menu
        }
        mirror.Take(page.Items);
        if (page.Thread is { } row)
        {
            Mark(t, row);
            t.T3!.Pending = row.Pending;
            // the list's line of it says what the read said (its dot, its title)
            int at = Rows.FindIndex(x => x.Id == row.Id);
            if (at >= 0 && Rows[at] != row)
            {
                // a working thread's time moves on with every read, and its line shows no time while it works: the
                // list is told only when what the line shows changed
                bool shows = Rows[at] with { Updated = row.Updated } != row || !row.Active;
                Rows[at] = row;
                if (shows) ListChanged?.Invoke();
            }
        }
        // more written than one page holds: on from the page's end; else from what T3 hasn't finished. A thread just opened
        // was read for its messages alone: its last turn is read again for what was run and changed, at once when it is idle
        after[id] = page.More && page.Next is { } next ? next : opening ? mirror.AfterOpen() : mirror.After();
        bool turn = opening && !page.More && !t.T3!.Active && mirror.Count > 0;
        T3Question? question = null;
        bool approval = false;
        if (t.T3!.Pending > 0)
        {
            // an Antigravity thread's question is not Bloom's to answer: it shows as waiting in T3
            if (!t.T3.ViewOnly) question = await ReadQuestion(Link, id, life.Token);
            approval = question is null; // T3 lists only questions: what waits is an approval, given in T3
        }
        if (shutdown) return;
        if (followed != t)
        {
            Next(false);
            return;
        }
        Render(t, question, approval);
        Next(page.More || turn);
    }

    /// After a read: the next at once when more is written than a page held, or a read found the lane busy meanwhile;
    /// else when Schedule says.
    private void Next(bool more)
    {
        if (shutdown) return;
        if (more || owed)
        {
            owed = false;
            _ = Tick();
        }
        else Schedule();
    }

    /// The chat made to read as the thread's items, with the question it waits on, and what was sent and isn't there yet.
    private void Render(ChatThread t, T3Question? question, bool approval)
    {
        string id = t.T3!.ThreadId!;
        var fresh = mirrors.TryGetValue(id, out var mirror) ? mirror.Messages(t.T3.Active) : new List<ChatMessage>();
        if (echoes.TryGetValue(id, out var sent))
        {
            // an echo goes once T3 has the message (a user message after those there were when it was sent), or after a while
            sent.RemoveAll(e => DateTime.UtcNow - e.At > TimeSpan.FromMinutes(2) || fresh.Where(m => m.Role == "user").Skip(e.UsersBefore).Any(m => Carries(m, e)));
            foreach (var e in sent)
            {
                fresh.Add(new ChatMessage { Role = "user", Text = e.Text, Files = e.Files });
                if (!t.T3.Active) fresh.Add(new ChatMessage { Role = "assistant", Streaming = true, Status = Tr("보내는 중…", "Sending…") });
            }
            if (sent.Count > 0 && t.T3.Active && fresh[^1].Role == "user") fresh.Add(new ChatMessage { Role = "assistant", Streaming = true });
        }
        if (failed.TryGetValue(id, out var no))
        {
            fresh.Add(new ChatMessage { Role = "user", Text = no.Text, Files = no.Files });
            fresh.Add(new ChatMessage { Role = "assistant", Error = true, Text = no.Note });
        }
        if (question is not null || approval)
        {
            var host = fresh.Count > 0 && fresh[^1] is { Role: "assistant", Error: false } ? fresh[^1] : null;
            if (host is null) fresh.Add(host = new ChatMessage { Role = "assistant" });
            host.Question = question;
            host.ApprovalWait = approval && question is null;
            if (host.Streaming)
                host.Status = question is not null ? Tr("답을 기다리는 중", "Waiting for reply") : t.T3.ViewOnly ? Tr("T3에서 기다리는 중", "Waiting in T3") : Tr("승인을 기다리는 중", "Waiting for approval");
        }
        if (T3Mirror.Apply(t.Messages, fresh)) updated(t);
    }

    /// T3's user message `m` is the one sent (`e`): the same words, or, where T3 cut it short (the mirror's text is then
    /// the part T3 gave, Sent, with … after it), the words sent start with that part. A message that ends in … by itself
    /// was not cut (its text is Sent), so it carries only its own words, not a later message that starts with them.
    private static bool Carries(ChatMessage m, Echo e) =>
        m.Text.Trim() == e.Text.Trim()
        || (m.Sent is { } part && m.Text != part && part.Trim() is { Length: > 0 } head && e.Text.TrimStart().StartsWith(head, StringComparison.Ordinal));

    // ── what the user does ─────────────────────────────────────────────────────────────────────

    internal static async Task<T3Question?> ReadQuestion(IT3Link link, string id, CancellationToken ct) =>
        await link.Pending(id, ct) is { RequestId.Length: > 0, Questions.Count: > 0 } p
            ? new T3Question(p.RequestId, p.Questions.Select(q => q.Question).ToList()) : null;

    /// Words for the chat: a new one becomes a thread in T3; an open one takes them into its running turn (or the next),
    /// or as the answer to the question it waits on. An Antigravity thread takes none (view-only).
    public void Send(ChatThread t, string text)
    {
        if (shutdown || t.T3 is not { } r || text.Trim().Length == 0) return;
        if (Barred(t)) return;
        if (r.ThreadId is null)
        {
            _ = OnItsWay(t, Launch(t, text));
            return;
        }
        _ = SendTo(t, r.ThreadId, text);
    }

    private async Task SendTo(ChatThread t, string id, string text)
    {
        failed.Remove(id);
        var echo = Add(id, text);
        var before = t.Messages.LastOrDefault();
        var question = before?.Question;
        Render(t, question, before?.ApprovalWait == true);
        var sent = await Link.Say(id, text, Guid.NewGuid().ToString(), question?.RequestId, life.Token);
        if (shutdown) return;
        var current = t.Messages.LastOrDefault();
        if (!sent.Ok || sent.How == "answered") Withdraw(id, echo);
        if (!sent.Ok)
        {
            failed[id] = (text, null, Notices.SentNote(sent));
            bool expired = sent.How == "no-question" && current?.Question?.RequestId == question?.RequestId;
            Render(t, expired ? null : current?.Question, current?.ApprovalWait == true);
            if ((expired || sent.How == T3Agent.NewQuestion) && ReferenceEquals(t, followed)) _ = Tick();
            return;
        }
        if (sent.How is "steered" or "queued" or "answered") Noted?.Invoke(t, Notices.SentNote(sent));
        // A new request can arrive before this acknowledgement. It belongs to the next interaction.
        if (current?.ApprovalWait == true || current?.Question is { } next && next.RequestId != question?.RequestId)
        {
            Render(t, current.Question, current.ApprovalWait);
            return;
        }
        t.T3!.Status = "running"; // until the next read says otherwise
        t.T3.Pending = 0;
        Render(t, null, false);
        failures = 0;
        if (ReferenceEquals(t, followed)) _ = Tick();
        _ = Refresh();
    }

    private Echo Add(string id, string text, List<string>? files = null)
    {
        if (!echoes.TryGetValue(id, out var list)) echoes[id] = list = new();
        var echo = new Echo(text, mirrors.TryGetValue(id, out var m) ? m.Messages(false).Count(x => x.Role == "user") : 0, DateTime.UtcNow, files);
        list.Add(echo);
        return echo;
    }

    // Several messages may be in flight for the same turn, including identical messages.
    private void Withdraw(string id, Echo? echo)
    {
        if (echo is not null && echoes.TryGetValue(id, out var list)) list.RemoveAll(e => ReferenceEquals(e, echo));
    }

    /// ■ or Esc: T3 interrupts the thread's turn (never an Antigravity one's).
    public async Task Stop(ChatThread t)
    {
        if (shutdown || t.T3?.ThreadId is not { } id || Barred(t)) return;
        var stopped = await Link.Stop(id, life.Token);
        if (shutdown) return;
        if (!stopped.Ok)
            Noted?.Invoke(t, Notices.StopNote(stopped));
        echoes.Remove(id);
        if (ReferenceEquals(t, followed)) _ = Tick();
    }

    /// The orange box's answers (by each question's text) to the question the thread waits on: whether T3 took them.
    public async Task<bool> Answer(ChatThread t, T3Question question, IReadOnlyDictionary<string, string> given)
    {
        if (shutdown || t.T3?.ThreadId is not { } id || Barred(t)) return false;
        if (t.Messages.LastOrDefault()?.Question?.RequestId != question.RequestId)
        {
            Noted?.Invoke(t, Notices.SentNote(new T3Agent.Sent(false, "no-question")));
            return false;
        }
        var sent = await Link.Answer(id, given, question.RequestId, life.Token);
        if (shutdown) return sent.Ok;
        Noted?.Invoke(t, Notices.SentNote(sent));
        if (sent.Ok && t.Messages.LastOrDefault()?.Question?.RequestId == question.RequestId)
        {
            t.T3!.Pending = 0;
            t.T3.Status = "running";
            Render(t, null, false);
        }
        if (ReferenceEquals(t, followed)) _ = Tick();
        return sent.Ok;
    }

    /// An Antigravity thread, or a new one on an Antigravity model: view-only, so the window says so and nothing goes to
    /// T3 (T3Agent refuses it too).
    private bool Barred(ChatThread t)
    {
        if (t.T3 is not { } r || !(r.ThreadId is null ? T3Threads.AntigravityModel(t.Model) : r.ViewOnly)) return false;
        Noted?.Invoke(t, T3Threads.ViewOnlyNote);
        return true;
    }

    /// The first message of a new chat: T3 makes the thread (in its project's own checkout, or a new scratch folder) at
    /// full access on the model picked (at the level picked, Configure), titled `title` (else after the words), with
    /// the uploads `attachments` (the `files` they are, shown on the message), and the chat follows it from then on.
    /// The new thread's id, or why there is none: no-model, busy (the launch before is still out), shutdown, or how
    /// T3's answer went (Got.Why; failed when it named no thread).
    private async Task<(string? Id, string Why)> Launch(ChatThread t, string text, string? title = null, JsonArray? attachments = null, List<string>? files = null)
    {
        var r = t.T3!;
        if (AiModels.T3Parts(t.Model) is not { } model)
        {
            Noted?.Invoke(t, Tr("먼저 모델을 선택하세요", "Select a model first"));
            return (null, "no-model");
        }
        if (t.Messages.Any(m => m.Streaming)) return (null, "busy");
        t.Title = title ?? TitleOf(text);
        t.Messages.Clear();
        t.Messages.Add(new ChatMessage { Role = "user", Text = text, Files = files });
        t.Messages.Add(new ChatMessage { Role = "assistant", Streaming = true, Status = Tr("T3에 스레드를 만드는 중…", "Creating thread in T3…") });
        updated(t);
        var project = Projects.FirstOrDefault(p => p.Id == r.ProjectId);
        (string, string)? effort = r.Effort is { } level && EffortsFor(t.Model, t) is { } e ? (e.OptionId, level) : null;
        var launch = t.Launch ??= new T3Launch();
        var args = LaunchArgs(t.Title, text, r.Scratch ? null : r.ProjectId, model.Instance, model.Model, project, launch.Id, attachments, effort, r.Options);
        var got = await launch.Send(Link, args, text, files, () => !shutdown, life.Token);
        if (shutdown) return (null, "shutdown");
        if (got.Node is not { } node || T3Wire.Launched(node) is not { } id)
        {
            t.Messages[^1].Streaming = false;
            t.Messages[^1].Status = null;
            t.Messages[^1].Error = true;
            t.Messages[^1].Text = LaunchNote(got.Why); // the words stay above it, to be sent again
            updated(t);
            return (null, got.Node is null ? got.Why : "failed");
        }
        r.ThreadId = id;
        r.Options = T3Wire.Options(args["modelSelection"]?["options"]);
        r.Effort = HeldEffort(r.Options)?.Value;
        t.T3ModelPicked = false;
        r.Status = "running";
        t.Id = "t3:" + id;
        chats[id] = t;
        Settings.Current.T3Pick = t.Model;
        Settings.Current.T3Project = r.Scratch ? ScratchKey : r.ProjectId;
        Settings.Save();
        // what was typed shows until T3's own copy of it is read
        echoes[id] = new List<Echo> { new(text, 0, DateTime.UtcNow, files) };
        if (followed is null && visible) followed = t;
        WatchFeed();
        _ = Refresh();
        if (ReferenceEquals(followed, t)) _ = Tick();
        else updated(t);
        return (id, "");
    }

    /// Why a launch made no thread (Got.Why), as the chat says it.
    internal static string LaunchNote(string why) =>
        why == "t3-off" ? Tr("T3에 연결할 수 없어 스레드를 만들지 못했습니다.", "Could not reach T3 to create a thread.")
        : why is T3Agent.ViewOnly or T3Agent.Unchecked ? Notices.SentNote(new T3Agent.Sent(false, why)) : Tr("T3에서 스레드를 만들지 못했습니다. 같은 메시지를 다시 보내면 동일한 요청으로 다시 시도합니다.", "T3 could not create the thread. Send the same message again to retry the request.");

    /// t3_thread_launch's arguments: a project's thread in that project's own checkout (`root`), a scratch one in a new
    /// folder; full access, the default interaction; the project's own options for its own model, with the level
    /// `effort` (its option's id and value) over them; the uploads `attachments`. T3Launch supplies the request id.
    internal static JsonObject LaunchArgs(string title, string text, string? projectId, string instance, string model, T3Project? project, string launchId, JsonArray? attachments = null, (string Id, string Value)? effort = null, JsonArray? changes = null)
    {
        var selection = new JsonObject { ["instanceId"] = instance, ["model"] = model };
        JsonArray? options = project is { Options: { } own } && project.Instance == instance && project.Model == model ? T3Wire.Options(own) : null;
        if (changes is not null) options = T3Wire.Overlay(options, changes);
        if (effort is { } level) options = T3Wire.WithOption(options, level.Id, level.Value);
        if (options is { Count: > 0 }) selection["options"] = options;
        var args = new JsonObject
        {
            ["title"] = title,
            ["message"] = text,
            ["modelSelection"] = selection,
            ["runtimeMode"] = "full-access",
            ["interactionMode"] = "default",
            ["clientRequestId"] = launchId,
        };
        if (attachments is { Count: > 0 }) args["attachments"] = attachments.DeepClone();
        if (projectId is not null)
        {
            args["projectId"] = projectId;
            args["workspaceStrategy"] = new JsonObject { ["type"] = "root" };
        }
        else args["scratch"] = true;
        return args;
    }

    private static string TitleOf(string text)
    {
        string first = text.Trim().Split('\n')[0].Trim();
        return first.Length > 60 ? first[..60] + "…" : first.Length == 0 ? Tr("새 T3 스레드", "New T3 Thread") : first;
    }

    /// T3 brought forward at the chat's thread (t3code://…, as the notices' T3에서 열기).
    public static bool OpenInT3(ChatThread t) => t.T3?.ThreadId is { } id && T3Threads.OpenThread(id);

    public void Shutdown()
    {
        shutdown = true;
        WatchFeed();
        timer?.Stop();
        wakeLater?.Stop();
        life.Cancel();
    }

    // ── QA pictures ────────────────────────────────────────────────────────────────────────────

    /// QA only: a list and projects as T3 might give them, with no call to T3.
    internal void SetForQa(List<T3Row> rows, List<T3Project> projects, T3Catalog? catalog = null)
    {
        Catalog = catalog;
        Rows = rows;
        Projects = projects;
        RememberRecent(RecentProject(rows, projects), rows);
        ListState = "";
        Connection(true);
        listedAt = DateTime.UtcNow;
        ListChanged?.Invoke();
    }

    /// QA only: a listed thread's chat shown with these items (and the question it waits on), with no call to T3.
    internal ChatThread ChatForQa(T3Row row, IEnumerable<T3Item> items, T3Question? question = null, bool approval = false)
    {
        var t = Chat(row);
        var mirror = new T3Mirror();
        mirror.Take(items);
        mirrors[row.Id] = mirror;
        t.T3!.Pending = question is not null || approval ? 1 : 0;
        Render(t, question, approval);
        return t;
    }
}
