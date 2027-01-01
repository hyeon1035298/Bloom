using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ai;

internal sealed class ChatMessage
{
    public string Role { get; set; } = "user"; // user | assistant
    public string Text { get; set; } = "";
    public long At { get; set; }
    public bool Error { get; set; }
    public string? Page { get; set; } // title of attached text (clipboard, screen text)
    public string? Image { get; set; } // a screen picture sent with it (Bloom Lens), a PNG under Local\lens
    public List<string>? Files { get; set; } // user: the attached files (copies in the thread's in\); assistant: files it made (out\)
    public string? Sent { get; set; } // user: the message as any model got it (time, a page's contents; Files are added by each side); null = Text (older files)

    public List<string>? Done { get; set; } // what the AI did on the PC with the user's yes ("✓ 옮기기: …", "✕ …")
    public List<ApiStep>? Steps { get; set; } // assistant, API chats: the model calls of an answer that used tools, sent again when the chat resumes
    public ApiTokens? Tokens { get; set; } // assistant, API chats: the tokens the provider counted for the answer (all its calls), shown under it
    [System.Text.Json.Serialization.JsonIgnore] public bool Streaming;
    [System.Text.Json.Serialization.JsonIgnore] public string? Status;
    [System.Text.Json.Serialization.JsonIgnore] public string? Model; // assistant, sent in this run: the model that writes it (the chat's own may change meanwhile)
    [System.Text.Json.Serialization.JsonIgnore] public string? Account; // and the AiAccount it was sent on, for Claude and ChatGPT (the one new chats use may change meanwhile)
    [System.Text.Json.Serialization.JsonIgnore] public readonly List<ToolAsk> Asks = new(); // waiting for the user
    [System.Text.Json.Serialization.JsonIgnore] public T3Question? Question; // a T3 chat's: the question its thread waits on (the orange box)
    [System.Text.Json.Serialization.JsonIgnore] public bool ApprovalWait; // a T3 chat's: its thread waits on an approval, given in T3
    [System.Text.Json.Serialization.JsonIgnore] public AnswerWork? Work; // a T3 chat's: what was read, run and changed for the answer
    [System.Text.Json.Serialization.JsonIgnore] public List<string>? Tools; // a chat T3 runs for Bloom: Work's tools one by one (a T3 chat has them in Done; here Done is saved with the chat)

    public void Fail(string reason)
    {
        Error = true;
        Text = Text.Length > 0 ? Text + "\n\n" + reason : reason;
    }
}

internal sealed class ChatThread : System.Text.Json.Serialization.IJsonOnDeserialized, System.Text.Json.Serialization.IJsonOnSerializing
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = Tr("새 대화", "New chat");
    public string Model { get; set; } = "sonnet"; // sonnet | opus | haiku | chatgpt:<Codex slug> | api:<provider>:<model> (AiModels)
    public string? Effort { get; set; } // a level of AiModels.Efforts(Model); null = the settings' level
    [System.Text.Json.Serialization.JsonIgnore] public LocalFastMode? FastMode { get; set; } // never a saved chat or account default
    public string? SessionId { get; set; }
    public string? SessionProvider { get; set; } // whose session SessionId is (null: claude, older files)
    public string? SessionAccount { get; set; } // the AiAccount it lives in (null: the default one, older files), where the chat goes on (ChatSides.AccountOf)
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool T3ModelPicked { get; set; } // an explicit choice for an existing thread, not a cached model to send back on resume
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public JsonArray? T3Options { get; set; } // only explicit changes that have not reached T3 yet
    [System.Text.Json.Serialization.JsonIgnore] public JsonArray? T3Observed; // never replay the server's display values
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? T3LastReply { get; set; } // last T3 message seen here: the reply, or the prompt if T3 asked before writing one
    [System.Text.Json.Serialization.JsonIgnore] public string? T3WaitingFor; // question shown in this session, across a model change
    [System.Text.Json.Serialization.JsonIgnore] internal T3Launch? Launch; // the unconfirmed first send survives replacing a session
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? T3ProjectKey { get; set; } // a T3 project id or ScratchKey, never the project path or name
    public bool SessionInFolder { get; set; } // a Claude session made in the chat's own folder (false: in ai\ itself, older files)
    public long Created { get; set; }
    public long Updated { get; set; }
    public string? Group { get; set; } // ChatGroup.Id; null = not in a group
    private List<ChatMessage> messages = [];
    private bool readFailed;
    internal ChatArchive? Archive { get; set; }
    internal int MessageCount => Archive?.Count ?? messages.Count;
    internal string Preview => Archive?.Preview ?? Search.ChatSearch.Preview(messages.LastOrDefault(m => m.Role == "assistant")?.Text);

    public List<ChatMessage> Messages
    {
        get
        {
            if (Archive is not null && !readFailed) TryLoad();
            return messages;
        }
        set
        {
            messages = value;
            Archive = null;
            readFailed = false;
        }
    }

    /// Opening or sending can retry a failed read. Painting the same view must not retry once per property.
    internal bool TryLoad()
    {
        if (Archive is null) return true;
        if (Archive.Open(Id) is { } saved)
        {
            Messages = saved;
            return true;
        }
        readFailed = true;
        return false;
    }

    /// Moving an entire group shouldn't keep every conversation in memory. The store serializes this copy at once.
    internal ChatThread ForSave() => Archive is null ? this : (ChatThread)MemberwiseClone();

    void System.Text.Json.Serialization.IJsonOnSerializing.OnSerializing()
    {
        if (!TryLoad()) throw new IOException("The saved conversation could not be read.");
    }

    // The home and the chat list both turn this into a local date as soon as they open.
    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized() => Json.CheckTime(Updated);

    [System.Text.Json.Serialization.JsonIgnore] public bool Busy => messages.Count > 0 && messages[^1].Streaming;

    /// The session is no longer one to resume: the next message starts another, in the account this one lives in.
    public void ForgetSession()
    {
        if (SessionId is null) return;
        SessionProvider ??= "claude";
        SessionAccount ??= AiAccounts.DefaultId(SessionProvider);
        SessionId = null;
    }

    [System.Text.Json.Serialization.JsonIgnore] public readonly HashSet<string> AlwaysAllowed = new(); // 이 대화에서 항상 허용
    [System.Text.Json.Serialization.JsonIgnore] public T3Ref? T3 { get; set; } // a chat of the window's T3 side (T3Chats): never saved, never in Chats.Threads
    public ChatHandoff? Handoff { get; set; } // T3에서 이어 하기: the T3 thread this conversation went on in

    private (string Title, MatchTarget Match)? titleMatch;

    /// The title as the chats list matches it, made again only once the title is another (not for each keystroke).
    [System.Text.Json.Serialization.JsonIgnore]
    public MatchTarget TitleMatch
    {
        get
        {
            string title = Title;
            if (titleMatch is { } had && had.Title == title) return had.Match;
            var made = new MatchTarget(title);
            titleMatch = (title, made);
            return made;
        }
    }
}

/// Where a conversation went on in T3 (T3에서 이어 하기): the thread, and after how many messages, where its line shows.
internal sealed class ChatHandoff
{
    public string ThreadId { get; set; } = "";
    public string? ProjectId { get; set; }
    public string Title { get; set; } = "";
    public int At { get; set; }
}

/// A folder of conversations in the AI chat window (chat-groups.json, in the order they were made).
internal sealed class ChatGroup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Folded { get; set; }
}

/// Conversations (one JSON file each under chats\) and their CLI sessions. A session left unused for
/// Settings.AiIdleMinutes (10 by default, 0 = never) is closed to give its memory back; the next message resumes it by id. A new
/// model or level restarts the session (resumed when the provider stays); a switch between Claude
/// and ChatGPT starts a new one that gets the conversation so far with the next message.
internal sealed partial class Chats
{
    private readonly Dispatcher ui;
    private readonly Dictionary<string, IChatSession> sessions = new();
    private readonly Dictionary<string, string> runsOn = new(); // the account each of `sessions` was started on (RunsOn)
    private readonly DispatcherTimer idle;
    private bool watchingIdle;
    private readonly string dir;
    private readonly ChatStore store;
    private bool shutdown;
    private readonly Func<ChatThread, string, IChatSession>? sessionFactory;
    private readonly string filesRoot;
    private readonly Func<string, IReadOnlyList<string>, Func<List<string>, string>, CancellationToken, Task<PreparedAttachments>> prepareAttachments;
    /// A message on its way to its session. It goes where the chat stood when it was sent, not to a pick made while its
    /// files were read.
    private sealed class Preparing(ChatMessage answer, Sent sent, LocalFastMode? speed, Action<string>? note)
    {
        public readonly ChatMessage Answer = answer;
        public readonly Sent Sent = sent;
        public readonly LocalFastMode? Speed = speed;
        public readonly Action<string>? Note = note;
        public readonly CancellationTokenSource Cancellation = new();
        public readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Sending;
    }
    /// What a chat was set to when a message was sent: its model and level, and for a chat T3 runs whether the model is a
    /// pick its thread has not got yet, with the options picked.
    private sealed record Sent(string Model, string? Effort, bool Picked, JsonArray? Options)
    {
        public static Sent Of(ChatThread t) => new(t.Model, t.Effort, t.T3ModelPicked, t.T3Options);
    }
    private readonly Dictionary<string, Preparing> preparing = new();
    private readonly Dictionary<string, Task> deletingFiles = new();
    private readonly Dictionary<string, List<Task>> retiredPreparations = new();
    private sealed class Finishing(ChatMessage answer, bool immediate, bool ok, string? error)
    {
        public readonly ChatMessage Answer = answer;
        public readonly bool Immediate = immediate;
        public readonly bool Ok = ok; // how the turn itself ended, what a finish cut short (세션 종료) completes the answer with
        public readonly string? Error = error;
        public readonly CancellationTokenSource Cancellation = new();
        public readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? SaveAsk; // the request id of the card asking whether to save the answer's file: blocks (AskToSave), while it waits
    }
    private readonly Dictionary<string, Finishing> finishing = new();
    private readonly Dictionary<string, Task> outputWork = new();
    private readonly Func<ChatOutputRequest, CancellationToken, Task<ChatOutputResult>> collectOutput;

    public readonly List<ChatThread> Threads = new();

    /// The chat window's T3 side: T3 Code's threads, followed and sent to (T3Chats).
    public readonly T3Chats T3;

    /// UI thread; the thread whose messages changed (streaming text, status, end of turn).
    public event Action<ChatThread>? Updated;

    /// UI thread; a CLI session started or ended (the chat window's live marks), or the accounts changed (AccountsChanged).
    public event Action? SessionsChanged;

    /// Every open CLI session ends (a switch that changes how sessions start); the conversations stay. One T3 runs goes
    /// on: T3 starts its sessions its own way.
    public void EndAll()
    {
        CancelPending();
        foreach (string id in warm.Keys.ToList()) DropWarm(id);
        foreach (var t in Threads.Where(t => !RunsInT3(t) && (IsLive(t) || preparing.ContainsKey(t.Id) || finishing.ContainsKey(t.Id))).ToList()) EndSession(t);
    }

    private bool RunsInT3(ChatThread t) => preparing.TryGetValue(t.Id, out var pending) ? AiModels.IsT3(pending.Sent.Model) : sessions.GetValueOrDefault(t.Id) is T3Session;

    /// The account signs out and its folder goes: the sessions that run on it end, whichever account new chats use.
    public void EndOn(string account)
    {
        foreach (string id in warm.Keys.Where(id => runsOn.GetValueOrDefault(id) == account).ToList()) DropWarm(id);
        foreach (var t in Threads.Where(t => sessions.ContainsKey(t.Id) && runsOn.GetValueOrDefault(t.Id) == account).ToList()) EndSession(t);
    }

    /// The accounts in 설정 changed (another one for new chats, one signed out): what shows a chat's account looks again.
    /// Nothing ends here: a conversation goes on with its own account (ChatSides.AccountOf), and a process started ahead
    /// on another one is replaced (PrintOf).
    public void AccountsChanged() => SessionsChanged?.Invoke();

    /// The conversation has a running CLI session (it answers at once; 세션 종료 gives its memory back). A pre-started
    /// process nobody has sent to isn't one yet.
    public bool IsLive(ChatThread t) => sessions.TryGetValue(t.Id, out var s) && s.Alive && !warm.ContainsKey(t.Id) || liveForQa.Contains(t.Id);

    private readonly HashSet<string> liveForQa = new();

    /// QA pictures: the conversation shows as having an open session (nothing runs).
    public void SetLiveForQa(ChatThread t, bool live)
    {
        if (live) liveForQa.Add(t.Id);
        else liveForQa.Remove(t.Id);
    }

    /// 세션 종료: the conversation's CLI process ends now (an answer being written stops); the conversation stays and its
    /// next message resumes the session by id. An answer T3 writes has to stop there: until T3 has ended the turn it shows
    /// as being written, and the session ends after it (Wire).
    public void EndSession(ChatThread t)
    {
        if (sessions.GetValueOrDefault(t.Id) is T3Session { Busy: true } remote)
        {
            remote.EndWhenDone = true;
            remote.Interrupt();
            return;
        }
        bool collectFiles = !preparing.TryGetValue(t.Id, out var preparation) || preparation.Sending;
        CancelPreStart(t);
        // an answer already in, still being finished (its files, or the question about saving them), ends as its turn did
        var answered = finishing.GetValueOrDefault(t.Id) is { Immediate: false } closing ? closing : null;
        bool completing = CancelFinish(t);
        if (completing) collectFiles = false;
        bool pending = CancelPreparation(t);
        bool removed = sessions.Remove(t.Id, out var s);
        if (!pending && !removed && !completing) return;
        s?.Dispose();
        if (answered is not null) Complete(t, answered.Answer, answered.Ok, answered.Error);
        else if (t.Busy) Finish(t, t.Messages[^1], false, AiErrors.SessionEnded, collectFiles, immediate: true);
        SessionsChanged?.Invoke();
    }

    public Chats(Dispatcher ui, Func<ChatThread, string, IChatSession>? sessionFactory = null, string? directory = null,
        Func<string, IReadOnlyList<string>, Func<List<string>, string>, CancellationToken, Task<PreparedAttachments>>? prepareAttachments = null,
        Func<ChatOutputRequest, CancellationToken, Task<ChatOutputResult>>? collectOutput = null)
    {
        this.ui = ui;
        T3 = new T3Chats(ui, t => Updated?.Invoke(t)) { Owned = Owns, SaveOwned = Save };
        store = new ChatStore(ui);
        this.collectOutput = collectOutput ?? ((request, token) => Task.FromResult(ChatOutput.Process(request, token)));
        this.sessionFactory = sessionFactory;
        this.prepareAttachments = prepareAttachments ?? PreparedAttachments.Copy;
        dir = directory ?? Paths.In("chats");
        filesRoot = directory is null ? Path.Combine(Paths.Local, "ai", "files") : Path.Combine(Path.GetDirectoryName(directory)!, "files");
        Directory.CreateDirectory(dir);
        foreach (string f in Directory.GetFiles(dir, "*.json"))
        {
            var t = ChatArchive.Read(f);
            // The id also names the file written or deleted later. A mismatched id must not target another chat.
            if (t.Id.Length > 0 && string.Equals(t.Id, Path.GetFileNameWithoutExtension(f), StringComparison.OrdinalIgnoreCase)
                && t.Id.TrimEnd(' ', '.').Length == t.Id.Length) Threads.Add(t);
            else StoreIssue.Report(f);
        }
        Threads.Sort((a, b) => b.Updated.CompareTo(a.Updated));
        LoadGroups();
        idle = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMinutes(1) };
        idle.Tick += (_, _) => ReapIdle();
        SessionsChanged += WatchIdle;
    }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // A change of chat backend starts a new conversation. Never continue the other backend's last chat implicitly.
    public ChatThread? Latest => Threads.Count > 0 && AiModels.IsT3(Threads[0].Model) == T3Session.On ? Threads[0] : null;

    public ChatThread New()
    {
        // 설정 > AI 'AI 채팅에 T3 사용': a new chat runs in T3, on T3's model (picked before the first send when none is known yet)
        string model = T3Session.On ? T3.BloomChatModel() ?? AiModels.T3Unset : AiModels.DefaultModel();
        var t = new ChatThread { Id = Guid.NewGuid().ToString("N")[..12], Model = model, Effort = AiModels.DefaultEffort(model), Created = Now, Updated = Now };
        return t; // saved (and listed) once it has a message
    }

    /// The thread's level, one its model takes.
    public static string EffortOf(ChatThread t) => EffortOf(t.Model, t.Effort, ChatSides.AccountFor(t, t.Model));

    private static string EffortOf(string model, string? effort, AiAccount account) => effort is not null ? AiModels.Fit(model, effort, account) : AiModels.DefaultEffort(model, account);

    /// The conversation goes on with this model from its next message; it also becomes the default for new ones. The
    /// other side (Claude ↔ ChatGPT ↔ omp ↔ API) keeps its own level; the same side keeps the thread's, fitted to the model.
    public static void SetModel(ChatThread? t, string model)
    {
        // a T3 chat's model is T3's: a new one picks it there (T3Chats.SetModel), an open one keeps its thread's
        if (t?.T3 is not null) return;
        if (AiModels.IsT3(model))
        {
            // a Bloom chat T3 runs (T3Session): T3's model from its next turn, and the next such chat's; the settings' side stays
            if (t is null || AiModels.T3Parts(model) is null || T3Threads.AntigravityModel(model)) return;
            t.T3ModelPicked = t.SessionProvider == "t3" && t.SessionId is not null;
            t.FastMode = null;
            if (t.Model != model) t.T3Options = t.T3Observed = null;
            t.Model = model;
            t.Effort = null;
            Settings.Current.T3Pick = model;
            Settings.Save();
            return;
        }
        bool sideChanged = AiModels.Provider(AiModels.Normalize(t?.Model ?? AiModels.DefaultModel())) != AiModels.Provider(model);
        var s = Settings.Current;
        s.AiProvider = AiModels.Provider(model);
        if (AiModels.OmpSlug(model) is { } ompSlug) s.OmpChatModel = ompSlug;
        else if (AiModels.GptSlug(model) is { } slug) s.GptModel = slug;
        else if (AiModels.IsApi(model)) s.ApiModel = model;
        else if (!AiModels.IsChatGpt(model)) s.AiModel = model;
        if (t is not null)
        {
            t.T3ModelPicked = false;
            t.T3Options = t.T3Observed = null;
            var account = ChatSides.AccountFor(t, model);
            if (t.Model != model || t.FastMode is { } speed && speed != LocalFastMode.Available(model, t)) t.FastMode = null;
            // a model on the user's own omp list may carry the level a chat starts at with it
            bool ownLevel = t.Model != model && AiModels.OmpSlug(model) is { } own && OmpModelList.EffortOf(own) is not null;
            t.Model = model;
            t.Effort = sideChanged || t.Effort is null || ownLevel ? AiModels.DefaultEffort(model, account) : AiModels.Fit(model, t.Effort, account);
        }
        Settings.Save();
    }

    /// A local picker commits the three choices together before either window pre-starts the process.
    public static void ChooseLocal(ChatThread? t, string model, string? effort, LocalFastMode? speed)
    {
        if (t?.T3 is not null || AiModels.IsT3(model) || t is not null && AiModels.IsT3(t.Model)) return;
        if (model != AiModels.Normalize(t?.Model ?? AiModels.DefaultModel())) SetModel(t, model);
        if (effort is not null) SetEffort(t, effort);
        if (t is null) return;
        t.FastMode = speed is not null && speed == LocalFastMode.Available(model, t) ? speed : null;
        // A pre-catalog chat may still say only "chatgpt". Bind a paid choice to the selected slug.
        if (t.FastMode is not null && t.Model == "chatgpt") t.Model = model;
    }

    /// A thinking level for the conversation, also the default on its side.
    public static void SetEffort(ChatThread? t, string level)
    {
        if (t?.T3 is not null) return;
        if (t is not null) t.Effort = level;
        string model = AiModels.Normalize(t?.Model ?? AiModels.DefaultModel());
        if (AiModels.IsOmp(model)) Settings.Current.OmpChatEffort = level;
        else if (AiModels.IsChatGpt(model)) Settings.Current.GptEffort = level;
        else if (AiModels.IsApi(model)) Settings.Current.ApiEffort = level;
        else Settings.Current.AiEffort = level;
        Settings.Save();
    }

    /// `quick`: sent from 빠른 AI (the launcher): a chat T3 runs has its thread archived in T3 once the answer is in.
    public void Send(ChatThread t, string text, string? page = null, string? pageTitle = null, string? image = null, IReadOnlyList<string>? files = null, bool quick = false, Action<string>? note = null)
    {
        // a T3 chat goes to its thread, running or not (words for a running turn steer it)
        if (t.T3 is not null)
        {
            if (!shutdown) T3.Send(t, text);
            return;
        }
        if (shutdown || t.Busy || !t.TryLoad()) return;
        Task deletion = Task.WhenAll(WhenDeleted(t), WhenFinished(t));
        if (t.Messages.Count == 0) t.Title = TitleOf(text, pageTitle ?? (files is { Count: > 0 } ? Path.GetFileName(files[0]) : null));
        // an omp chat's slash command goes to omp as it is (omp reads one only at the very start of the message) when it is
        // read-only; one that would change the omp shared with every other session is answered here; any other "/word" is a message
        string? command = AiModels.Provider(t.Model) == "omp" && page is null && image is null && files is not { Count: > 0 } && OmpCli.IsSlash(text.Trim())
            ? OmpCli.SlashName(text) : null;
        bool slash = command is not null && OmpCli.SlashAllowed.Contains(command);
        string prompt = slash ? text.Trim() : ClaudeSession.LocalTime() + "\n" + (page is null ? text : $"<page title=\"{Esc(pageTitle ?? "")}\">\n{page}\n</page>\n\n{text}");
        // kept with the message so an API session started later sends it again as it went now (ApiSession.Past)
        var user = new ChatMessage { Role = "user", Text = text, At = Now, Page = pageTitle, Image = image, Sent = prompt };
        t.Messages.Add(user);
        string side = AiModels.Provider(t.Model);
        var answer = new ChatMessage
        {
            Role = "assistant",
            At = Now,
            Streaming = true,
            Status = Tr("생각하는 중…", "Thinking…"),
            Model = t.Model,
            Account = side is "claude" or "chatgpt" ? ChatSides.AccountOf(t, side).Id : null,
        };
        t.Messages.Add(answer);
        T3.OwnerChanged(t);
        if (command is not null && OmpLocalAnswer(command) is { } said)
        {
            answer.Text = said;
            Touch(t);
            Updated?.Invoke(t);
            Finish(t, answer, true, null);
            return;
        }
        var pending = new Preparing(answer, Sent.Of(t), LocalFastMode.Current(t), note);
        preparing[t.Id] = pending;
        Touch(t);
        Updated?.Invoke(t);

        string[] sources = files?.Take(MaxFiles).ToArray() ?? Array.Empty<string>();
        string folder = ThreadFiles(t);
        bool inline = AiModels.Inline(t.Model);
        _ = PrepareAndSend(t, user, pending, prompt, image, sources, folder, inline, UnavailableNote(), deletion, slash, quick);
    }

    /// What Bloom answers itself to an omp slash command it doesn't send: where earlier chats are (/resume), or that the
    /// command changes the omp every session of the user shares (SlashRefused); null = it goes to omp.
    internal static string? OmpLocalAnswer(string command)
    {
        if (command == "resume")
            // each Bloom conversation keeps its own omp session: an older one is picked from the list, not swapped in here
            return Tr("Bloom에서는 대화마다 omp 세션이 따로 있습니다. 지난 대화는 **왼쪽 목록**(또는 `Ctrl+F` 대화 찾기)에서 선택하면 이어집니다. 터미널의 omp 세션은 omp에서 `/resume`으로 여세요.",
                "Each chat in Bloom has its own omp session. Select a past chat from the **left sidebar** (or press `Ctrl+F` to search chats) to resume it. To open a terminal omp session, run `/resume` in omp.");
        if (!OmpCli.SlashRefused.Contains(command)) return null;
        return Tr($"`/{command}` 명령은 Bloom 채팅에서 쓰지 않습니다. omp 설정은 다른 세션과 함께 쓰므로 설정 명령은 omp 터미널에서 실행하세요. 여기서 쓸 수 있는 명령은 다음과 같습니다. ",
            $"The `/{command}` command is not used in Bloom chat. Since omp settings are shared across sessions, run configuration commands in the omp terminal. You can use ")
            + string.Join(" ", OmpCli.SlashAllowed.Select(c => "`/" + c + "`"));
    }

    /// What an inlined file that can't be read becomes ("{0}" = its name), for the model to tell the user.
    internal static string UnavailableNote()
    {
        string nameSlot = "{0}";
        return Tr($"\n\n<attachment name=\"{nameSlot}\">(이 형식은 여기서 열 수 없습니다 — 내용을 읽지 못했다고 알려 주세요)</attachment>", $"\n\n<attachment name=\"{nameSlot}\">(This format cannot be opened here — please let the user know the content could not be read)</attachment>");
    }

    internal Task WhenPrepared(ChatThread t) => preparing.TryGetValue(t.Id, out var pending) ? pending.Completion.Task : Task.CompletedTask;
    internal Task WhenDeleted(ChatThread t) => deletingFiles.TryGetValue(t.Id, out var pending) ? pending : Task.CompletedTask;
    internal Task WhenFinished(ChatThread t) => outputWork.TryGetValue(t.Id, out var pending) ? pending : Task.CompletedTask;

    private async Task PrepareAndSend(ChatThread t, ChatMessage user, Preparing pending, string prompt,
        string? image, string[] sources, string folder, bool inline, string unavailable, Task deletion, bool slash = false, bool quick = false)
    {
        PreparedAttachments? attached = null;
        IChatSession? session = null;
        bool viaT3 = AiModels.IsT3(t.Model);
        bool Current() => preparing.TryGetValue(t.Id, out var current) && ReferenceEquals(current, pending);
        try
        {
            var token = pending.Cancellation.Token;
            await deletion.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (sources.Length > 0)
                attached = await Task.Run(() => prepareAttachments(folder, sources, inline ? list => Inline(list, unavailable) : _ => "", token), token).ConfigureAwait(false);
            // A failed local copy must not turn a T3 request with files into an unrelated text-only request.
            string? rejected = viaT3 && sources.Length > 0 && attached?.Files.Count != sources.Length
                ? T3Chats.Rejects(sources).FirstOrDefault().Why ?? "unreadable" : null;
            var images = new List<string>();
            if (image is not null) images.Add(image);
            await OnUi(() => Current() && !viaT3 && AiModels.IsChatGpt(pending.Sent.Model) ? GptCatalog.RefreshAsync(() => ChatSides.AccountOf(t, "chatgpt"), token) : Task.FromResult(true)).ConfigureAwait(false);
            bool ready = await OnUi(() => Current() && viaT3 && rejected is null && AiModels.IsT3(t.Model) ? PrepareT3(t) : Task.FromResult(true)).ConfigureAwait(false);
            var started = await OnUi(() =>
            {
                if (!Current()) return Task.FromResult(new SessionStart(false));
                // A provider change while copying files must not give this already submitted prompt to the other side.
                if (viaT3 != AiModels.IsT3(t.Model)) return Task.FromResult(new SessionStart(false, AiErrors.Stopped));
                // A failed lookup is not an empty T3 workspace. Never silently send the prompt to a scratch folder.
                if (!ready) return Task.FromResult(new SessionStart(false, T3Session.Wanted ? T3Session.UnreachedNote : T3Session.OffNote));
                if (rejected is not null) return Task.FromResult(new SessionStart(false, T3Chats.RejectNote(rejected)));
                if (attached is { Files.Count: > 0 })
                {
                    user.Files = attached.Files;
                    attached.Accept();
                    // T3 runs in its own project, not in Bloom's AI folder. Give it the files, not local relative paths.
                    if (viaT3) images.AddRange(attached.Files);
                    else
                    {
                        images.AddRange(attached.Files.Where(f => ImageType(f) is not null));
                        prompt += inline ? attached.Inline : "\n\n<attachments>\n" + string.Join("\n", attached.Files.Select(f => "- " + FilesRel(t, pending.Sent.Model) + "/" + Path.GetRelativePath(folder, f).Replace('\\', '/'))) + "\n</attachments>";
                    }
                    Save(t);
                    Updated?.Invoke(t);
                }
                if (!Current()) return Task.FromResult(new SessionStart(false));
                // Turning Fast on while an attachment is being prepared applies only to the next message.
                // A chat sent with no T3 model yet has one only now, from T3's list or the user (PrepareT3).
                session = SessionFor(t, out string? resume, out bool fresh, out bool start, speed: pending.Speed, sent: pending.Sent.Model == AiModels.T3Unset ? null : pending.Sent);
                if (session is T3Session onT3)
                {
                    onT3.ArchiveWhenDone = quick;
                    onT3.PreviousReply = t.T3LastReply;
                    onT3.WaitingFor = t.T3WaitingFor;
                    // Only the clock line and provider history are generated. Page contents belong to the request.
                    if (resume is null && onT3.SessionId is null) onT3.LaunchBody = prompt[(prompt.IndexOf('\n') + 1)..];
                }
                if (!Current()) return Task.FromResult(new SessionStart(false));
                var preStarted = TakeWarm(t, session);
                if (preStarted?.InitId is not null)
                {
                    t.SessionInFolder = session is ClaudeSession { InFolder: true }; // the id it kept: where that process runs goes with it
                    Save(t);
                }
                if (fresh && !slash) prompt = Earlier(t) + prompt; // a slash command is read by omp only at the very start of the message
                turnStarted[t.Id] = DateTime.UtcNow.AddSeconds(-1);
                if (Settings.Current.AiTitles && !slash) leads[t.Id] = new ChatTitles.Lead();
                else leads.Remove(t.Id);
                return start ? session.StartAsync(resume, token) : preStarted is not null ? preStarted.Start.WaitAsync(token) : Task.FromResult(new SessionStart(true));
            }).ConfigureAwait(false);
            bool sent = false;
            if (started.Success)
                sent = await OnUi(() =>
                {
                    if (!Current() || session is null) return Task.FromResult(false);
                    pending.Sending = true;
                    return session.SendAsync(prompt, images, token);
                }).ConfigureAwait(false);
            await OnUi(() =>
            {
                if (!Current()) return Task.FromResult(false);
                preparing.Remove(t.Id);
                if (!started.Success && session is not null && sessions.TryGetValue(t.Id, out var current) && ReferenceEquals(current, session))
                {
                    sessions.Remove(t.Id);
                    session.Dispose();
                }
                if (!sent) Finish(t, pending.Answer, false, started.Error ?? Tr("메시지를 보내지 못했습니다. 다시 보내세요.", "Failed to send message. Please send again."), pending.Sending);
                else
                {
                    // Neither exec nor an older app-server can change speed for just this turn. Only reset the submitted choice;
                    // a different choice made while this message was being prepared belongs to the next one.
                    if (pending.Speed is not null && ReferenceEquals(t.FastMode, pending.Speed)
                        && session is CodexSession or CodexAppSession { OnFallback: true } or CodexAppSession { PerTurnSpeed: false })
                    {
                        t.FastMode = null;
                        pending.Note?.Invoke(Tr("Fast mode를 쓸 수 없어 일반 속도로 답합니다.", "Fast mode is unavailable. Replying at standard speed."));
                    }
                }
                SessionsChanged?.Invoke();
                return Task.FromResult(true);
            }).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            try
            {
                await OnUi(() =>
            {
                if (!Current()) return Task.FromResult(false);
                preparing.Remove(t.Id);
                if (sessions.TryGetValue(t.Id, out var current) && ReferenceEquals(current, session))
                {
                    sessions.Remove(t.Id);
                    current.Dispose();
                }
                Finish(t, pending.Answer, false, e is OperationCanceledException ? AiErrors.Stopped : e.Message, pending.Sending);
                SessionsChanged?.Invoke();
                return Task.FromResult(true);
            }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ui.HasShutdownStarted) { }
        }
        finally
        {
            attached?.Dispose();
            pending.Cancellation.Dispose();
            pending.Completion.TrySetResult();
        }
    }

    private Task<T> OnUi<T>(Func<Task<T>> action) => ui.HasShutdownStarted
        ? Task.FromCanceled<T>(new CancellationToken(true))
        : ui.CheckAccess() ? action() : ui.InvokeAsync(action).Task.Unwrap();

    private bool CancelPreparation(ChatThread t)
    {
        if (!preparing.Remove(t.Id, out var pending)) return false;
        foreach (string id in retiredPreparations.Keys.ToArray())
        {
            retiredPreparations[id].RemoveAll(task => task.IsCompleted);
            if (retiredPreparations[id].Count == 0) retiredPreparations.Remove(id);
        }
        if (!retiredPreparations.TryGetValue(t.Id, out var retired)) retiredPreparations[t.Id] = retired = new();
        retired.Add(pending.Completion.Task);
        _ = pending.Cancellation.CancelAsync();
        return true;
    }

    private string ThreadFiles(ChatThread t) => Path.Combine(filesRoot, t.Id);

    /// A chat T3 runs, before its session: T3's projects read (its thread is made in one), and a model when it has none
    /// yet (a new chat made before anything of T3's was read). With none found, the send says to pick one.
    private async Task<bool> PrepareT3(ChatThread t)
    {
        if (!T3Session.On || !T3.Present) return false;
        if (t.SessionProvider == "t3" && t.SessionId is not null && AiModels.T3Parts(t.Model) is not null) return true;
        if (t.T3ProjectKey is null && !await T3.EnsureProjects()) return false;
        if (!T3Session.On || !T3.Present || !AiModels.IsT3(t.Model)) return false;
        if (t.SessionProvider != "t3" || t.SessionId is null)
            t.T3ProjectKey ??= T3.BloomChatProject().ProjectId ?? T3Chats.ScratchKey;
        if (t.Model == AiModels.T3Unset && await T3.BloomChatModelAsync() is { } model && t.Model == AiModels.T3Unset && T3Session.On)
            t.Model = model; // don't overwrite a choice made while the catalog was loading
        return true;
    }

    /// A T3 thread a Bloom chat runs in (T3Session's session id): the window's T3 list leaves it out.
    private bool Owns(string threadId) => Threads.Exists(t => t.SessionProvider == "t3" && t.SessionId == threadId);

    private static string Esc(string s) => s.Replace("\"", "'");

    // ── files in a conversation ─────────────────────────────────────────────────────────────────
    /// Attached files: at most this many per message, each at most this big.
    public const int MaxFiles = 10;
    public const long MaxFileBytes = 50L * 1024 * 1024;

    private readonly Dictionary<string, DateTime> turnStarted = new();

    private readonly Dictionary<string, ChatTitles.Lead> leads = new(); // the start of each answer, for its title line

    /// The answer's text without its title line; a finished title line renames the conversation.
    private string Shown(ChatThread t, string piece)
    {
        if (!leads.TryGetValue(t.Id, out var lead)) return piece;
        string shown = lead.Take(piece, out string? field, out string? task);
        if (task is not null)
        {
            string model = t.Messages[^1].Model ?? t.Model;
            t.Title = ChatTitles.Compose(model, field ?? "", task, ChatSides.AccountFor(t, model));
        }
        return shown;
    }

    /// The thread's folder as the sessions see it (relative to Local\ai; "." for a Claude CLI run in it) and on disk.
    /// `model`: the one the session runs, when that is not the chat's own any more.
    public static string FilesRel(ChatThread t, string? model = null) => ClaudeInFolder(t, model) ? "." : "files/" + t.Id;

    /// A Claude chat runs its CLI in its own folder, where nothing of the other chats can be read without a card. A
    /// session made in ai\ itself before is resumed there: Claude Code finds a session by the folder it began in.
    public static bool ClaudeInFolder(ChatThread t, string? model = null) =>
        AiModels.Provider(model ?? t.Model) == "claude" && (t.SessionInFolder || ResumeFor(t, "claude", ChatSides.AccountOf(t, "claude").Id) is null);

    public static string FilesDir(ChatThread t) => Path.Combine(Paths.Local, "ai", "files", t.Id);

    /// The media type Claude takes for a picture, or null when the file is not one.
    public static string? ImageType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => null,
    };

    /// ChatGPT reads no files itself: text files go into the message (each up to 200 KB), pictures as images, and the
    /// rest is named so it can say it could not open them.
    internal static string Inline(List<string> attached, string unavailable)
    {
        var sb = new StringBuilder();
        foreach (string f in attached)
        {
            string name = Path.GetFileName(f);
            if (ImageType(f) is not null) continue;
            if (TextOf(f) is { } text) sb.Append($"\n\n<attachment name=\"{Esc(name)}\">\n{text}\n</attachment>");
            else sb.Append(unavailable.Replace("{0}", Esc(name), StringComparison.Ordinal));
        }
        return sb.ToString();
    }

    /// A file's text when it is text (UTF-8, no NUL, at most 200 KB), else null.
    private static string? TextOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 200 * 1024) return null;
            byte[] bytes = File.ReadAllBytes(path);
            if (Array.IndexOf(bytes, (byte)0) >= 0) return null;
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return null;
        }
    }

    /// The conversation so far, for a session that has not seen it (Claude ↔ ChatGPT).
    private static string Earlier(ChatThread t)
    {
        var sb = new StringBuilder();
        foreach (var m in t.Messages.Take(t.Messages.Count - 2).Where(m => !m.Error && m.Text.Length > 0).TakeLast(16))
            sb.Append(m.Role == "user" ? "User: " : "Assistant: ").Append(m.Text.Length > 2000 ? m.Text[..2000] + "…" : m.Text).Append("\n\n");
        return sb.Length == 0 ? "" : "<earlier_conversation>\n" + sb.ToString().TrimEnd() + "\n</earlier_conversation>\n\n";
    }

    private static string TitleOf(string text, string? page)
    {
        string first = text.Trim().Split('\n')[0].Trim();
        if (first.Length == 0 && page is not null) first = page;
        return first.Length > 42 ? first[..42] + "…" : first.Length == 0 ? Tr("새 대화", "New chat") : first;
    }

    /// Off: ChatGPT chats run one `codex exec` per turn as before (WarmBench compares the two).
    internal bool CodexAppServer = true;

    /// A ChatGPT conversation's session: a long-lived `codex app-server`, on `codex exec` when that won't start.
    private IChatSession ChatGptSession(ChatThread t, string model, string effort, string? home, bool fastMode)
    {
        // A delayed fallback must keep the submitted choice, not one picked for the next message.
        string files = FilesRel(t, model), id = t.Id;
        CodexSession Exec() => new(model, effort, files, id) { AccountHome = home };
        return CodexAppServer ? new CodexAppSession(model, effort, id, Exec) { AccountHome = home, FastMode = fastMode } : Exec();
    }

    /// The account a session on `provider` runs on, as `runsOn` keeps it: "" for a side whose accounts are not Bloom's.
    private static string RunsOn(string provider, AiAccount account) => provider is "claude" or "chatgpt" ? account.Id : "";

    /// `warming`: the pre-start (Chats.PreStart) makes the conversation's process ahead of its message; it is listed as
    /// warm and not as a live session until the message takes it over. `sent`: what the message was sent with, where the
    /// chat may stand on something else by now.
    private IChatSession SessionFor(ChatThread t, out string? resume, out bool fresh, out bool start, LocalFastMode? speed, Sent? sent = null, bool warming = false)
    {
        resume = null;
        fresh = false;
        start = false;
        sent ??= Sent.Of(t);
        string model = sent.Model, provider = AiModels.Provider(model);
        var account = ChatSides.AccountOf(t, provider);
        string effort = EffortOf(model, sent.Effort, account);
        bool fastMode = speed is not null && speed == LocalFastMode.Current(t);
        sessions.TryGetValue(t.Id, out var s);
        bool matches = s is not null && s.Model == model && s.Effort == effort && s.FastMode == fastMode;
        if (s is not null && warm.TryGetValue(t.Id, out var preStarted) && ReferenceEquals(preStarted.Session, s))
        {
            if (matches && Usable(preStarted) && preStarted.Print == PrintOf(t, model, effort))
            {
                resume = preStarted.Resume; // started with it already; the earlier conversation is still owed when it had no session to resume
                fresh = resume is null && t.Messages.Count > 2;
                return s;
            }
            DropWarm(t.Id); // it has died, or was launched for other inputs than this send's: a new one starts
            s = null;
        }
        // one on an account that signed out or left meanwhile is not gone on with
        if (matches && s is { Alive: true } && !sent.Picked && runsOn.GetValueOrDefault(t.Id) == RunsOn(provider, account)) return s;
        if (s is not null)
        {
            if (!DropWarm(t.Id)) s.Dispose();
            sessions.Remove(t.Id);
        }
        s = sessionFactory is not null ? sessionFactory(t, effort)
            : Demo.On ? new DemoSession(model, effort)
            : provider == "api" ? new ApiSession(model, effort, t.Id, ApiSession.Past(t.Messages), UnavailableNote(), ThreadFiles(t))
            : provider == "omp" ? new OmpSession(model, effort, t.Id)
            : provider == "t3" ? new T3Session(model, effort, T3.Link, () => t.Title, () => T3.BloomChatProject(t.T3ProjectKey))
            {
                ModelPicked = sent.Picked,
                Choices = sent.Options,
                FirstSend = t.Launch ??= new T3Launch(),
            }
            : provider == "chatgpt" ? ChatGptSession(t, model, effort, account.Home, fastMode)
            : new ClaudeSession(model, effort, FilesRel(t, model), "Bloom · " + (t.Messages.Count > 0 ? (t.Title.Length > 40 ? t.Title[..40] + "…" : t.Title) : Tr("새 대화", "New chat"))) { AccountHome = account.Home, FastMode = fastMode, Folder = ClaudeInFolder(t, model) ? ThreadFiles(t) : null };
        // a session lives in its account's folder: under another account it starts fresh, with the chat so far given to it;
        // an API session always starts from the saved chat itself (ApiSession.Past), so it is neither resumed nor told it
        bool api = provider == "api";
        resume = ResumeFor(t, provider, account.Id);
        fresh = !api && resume is null && t.Messages.Count > 2;
        Wire(t, s, provider, account);
        start = true;
        if (warming) warm[t.Id] = new WarmSession(s, resume, provider, account.Id, PrintOf(t, model, effort));
        sessions[t.Id] = s;
        runsOn[t.Id] = RunsOn(provider, account);
        if (!warming) SessionsChanged?.Invoke();
        return s;
    }

    private void Finish(ChatThread t, ChatMessage m, bool ok, string? error, bool collectFiles = true, bool immediate = false)
    {
        if (finishing.ContainsKey(t.Id)) return;
        m.Status = null;
        m.Asks.Clear();
        if (leads.Remove(t.Id, out var lead)) m.Text += lead.Flush();
        string model = m.Model ?? t.Model;
        // an API answer with nothing in it (a title line only, once stripped) and no tool call is no answer
        if (ok && AiModels.IsApi(model) && m.Text.Trim().Length == 0 && m.Steps is not { Count: > 0 })
        {
            ok = false;
            error = AiErrors.ApiNoAnswer(AiModels.ApiProviderOf(model)?.Name ?? "API");
        }
        DateTime? since = turnStarted.Remove(t.Id, out var started) ? started : null;
        // ```file: blocks are saved only for an answer that finished, and as 파일 쓰기 (the 권한) says: 사용 안 함 saves none,
        // 매번 묻기 asks first (below) — replacing a file included — and 항상 허용 saves
        string write = ToolPermissions.Of(ToolPermissions.Write);
        bool fenced = ok && write != ToolPermissions.Off && AiModels.Inline(model) && m.Text.Contains("```file:", StringComparison.Ordinal);
        if (!collectFiles || (since is null && !fenced))
        {
            Complete(t, m, ok, error);
            return;
        }
        var pending = new Finishing(m, immediate, ok, error);
        finishing[t.Id] = pending;
        foreach (string id in outputWork.Where(pair => pair.Value.IsCompleted).Select(pair => pair.Key).ToArray()) outputWork.Remove(id);
        outputWork[t.Id] = pending.Completion.Task;
        if (immediate) Complete(t, m, ok, error);
        string nameSlot = "{0}";
        string saved = Tr($"**{nameSlot}** 파일을 저장했습니다", $"**{nameSlot}** saved");
        var snapshot = new ChatOutputRequest(m.Text, Path.Combine(ThreadFiles(t), "out"), since, fenced, saved);
        if (fenced && write == ToolPermissions.Ask && !t.AlwaysAllowed.Contains(ToolPermissions.Write))
        {
            AskToSave(t, pending, snapshot, ok, error);
            return;
        }
        _ = FinishOutput(t, pending, snapshot, ok, error);
        Updated?.Invoke(t);
    }

    /// What an answer's file: blocks wait on when 파일 쓰기 is 매번 묻기: a card listing the files (and which replace one),
    /// whose answer carries on with the finish — yes saves them, no leaves the blocks in the text. The finish stays open
    /// meanwhile (a stop answers no, Stop; the session's end or the chat's deletion ends it, CancelFinish).
    private void AskToSave(ChatThread t, Finishing pending, ChatOutputRequest request, bool ok, string? error)
    {
        var files = ChatOutput.FencedFiles(request.Text);
        // the card shows the files whole or they are not asked about (the same budget as a tool call's card, Asked): files
        // too big for it are not saved, and the blocks stay in the text
        var detail = new StringBuilder();
        bool fits = files.Sum(f => (long)f.Name.Length + f.Content.Length) <= ToolText.MaxPayload;
        if (fits)
            foreach (var (name, content) in files)
            {
                bool replaces = File.Exists(Path.Combine(request.Directory, name));
                detail.Append(detail.Length > 0 ? "\n" : "").Append(ToolText.Block(replaces ? Tr($"{name}, 이미 있는 파일을 덮어씁니다", $"{name}, overwrites existing file") : Tr($"{name}, 새 파일", $"{name}, new file"), content));
            }
        if (!fits || detail.Length > ToolText.MaxPayload * 2)
        {
            (pending.Answer.Done ??= new()).Add("✕ " + Tr("내용이 너무 커서 승인 카드에 모두 표시할 수 없어 거절했습니다", "Declined because the content is too large to display in the approval card"));
            _ = FinishOutput(t, pending, request with { Fenced = false }, ok, error);
            return;
        }
        string names = ToolText.Line(string.Join(", ", files.Select(f => f.Name)));
        var ask = new ToolAsk(Guid.NewGuid().ToString("N"), "file", "{}", Tr($"파일 저장: {names}", $"Save file: {names}"), ToolPermissions.Write) { Detail = detail.ToString() };
        pending.SaveAsk = ask.RequestId;
        saveAsks[ask.RequestId] = allow =>
        {
            if (!finishing.TryGetValue(t.Id, out var current) || !ReferenceEquals(current, pending)) return; // stopped or ended meanwhile
            pending.SaveAsk = null;
            _ = FinishOutput(t, pending, allow ? request : request with { Fenced = false }, ok, error);
        };
        // a finish that ends here (the session's end, the chat deleted) completes at once: whatever waits for it goes on
        pending.Cancellation.Token.Register(() => pending.Completion.TrySetResult());
        pending.Answer.Asks.Add(ask);
        pending.Answer.Status = Tr("승인 대기", "Awaiting approval");
        Updated?.Invoke(t);
        AskWaiting?.Invoke(t, ask);
    }

    /// The answers to the save questions (AskToSave) still waiting, by request id.
    private readonly Dictionary<string, Action<bool>> saveAsks = new();

    private async Task FinishOutput(ChatThread t, Finishing pending, ChatOutputRequest snapshot, bool ok, string? error)
    {
        ChatOutputResult? result = null;
        try
        {
            try
            {
                result = await Task.Run(() => collectOutput(snapshot, pending.Cancellation.Token), pending.Cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (pending.Cancellation.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                Log.Error("chat output", e);
                ok = false;
                error = e.Message;
            }
            if (pending.Cancellation.IsCancellationRequested) return;
            await OnUi(() =>
            {
                if (shutdown || !finishing.TryGetValue(t.Id, out var current) || !ReferenceEquals(current, pending)) return Task.FromResult(false);
                finishing.Remove(t.Id);
                if (result is not null)
                {
                    pending.Answer.Text = result.Text;
                    pending.Answer.Files = result.Files?.ToList();
                }
                if (pending.Immediate)
                {
                    Save(t);
                    Updated?.Invoke(t);
                }
                else Complete(t, pending.Answer, ok, error);
                return Task.FromResult(true);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ui.HasShutdownStarted) { }
        finally
        {
            pending.Cancellation.Dispose();
            pending.Completion.TrySetResult();
        }
    }

    private bool CancelFinish(ChatThread t)
    {
        if (!finishing.Remove(t.Id, out var pending)) return false;
        // a save question still waiting goes with the finish it belongs to — its card too — on every way out (the session's
        // end, the chat deleted): a late click then finds nothing and saves nothing
        if (pending.SaveAsk is { } id)
        {
            saveAsks.Remove(id);
            pending.Answer.Asks.RemoveAll(a => a.RequestId == id);
            if (pending.Answer.Asks.Count == 0 && pending.Answer.Streaming) pending.Answer.Status = null;
            pending.SaveAsk = null;
        }
        _ = pending.Cancellation.CancelAsync();
        return true;
    }

    private void Complete(ChatThread t, ChatMessage m, bool ok, string? error)
    {
        m.Streaming = false;
        m.Status = null;
        m.Asks.Clear();
        if (m.Work is { Running: not null } work) m.Work = work with { Running = null }; // stopped, or T3 lost sight of: nothing runs for it here
        if (!ok)
        {
            // an API session's errors are already worded (ApiClient) and name their provider
            string model = m.Model ?? t.Model;
            string e = error is null ? AiErrors.Failed : AiModels.IsApi(model) || AiModels.IsT3(model) ? error : AiModels.IsOmp(model) ? AiErrors.Omp(error, details: true) : AiErrors.Friendly(error, AiModels.IsChatGpt(model), details: true);
            m.Fail(e);
        }
        Touch(t);
        T3.OwnerChanged(t);
        Updated?.Invoke(t);
    }

    // ── how full the model's memory is (omp chats only) ─────────────────────────────────────────
    private readonly Dictionary<string, OmpUsage> usages = new();
    private readonly HashSet<string> compacting = new();

    /// UI thread; the numbers of this conversation's omp session changed, or a tidy-up of it started or ended.
    public event Action<ChatThread>? UsageChanged;

    /// What the model holds in this conversation (read after each turn); null for a chat on another side, or before omp has said.
    public OmpUsage? UsageOf(ChatThread t) => AiModels.Provider(t.Model) == "omp" && usages.TryGetValue(t.Id, out var u) ? u : null;

    public bool IsCompacting(ChatThread t) => compacting.Contains(t.Id);

    /// Opening a conversation refreshes its provider state. Never start a model or send a prompt here.
    public void RefreshUsage(ChatThread t)
    {
        T3.SelectOwner(t);
        if (sessions.TryGetValue(t.Id, out var s) && s.Alive && s is IContextGauge g) g.RefreshUsage();
    }

    /// 정리: omp summarises the earlier part of the conversation (the messages on screen stay; only what the model remembers shrinks).
    public bool Compact(ChatThread t)
    {
        if (t.Busy || IsCompacting(t) || AiModels.Provider(t.Model) != "omp" || t.Messages.Count == 0) return false;
        var s = SessionFor(t, out string? resume, out _, out bool start, speed: null);
        if (s is not IContextGauge gauge) return false;
        if (!start) return gauge.Compact("");
        // no omp process of this conversation is running (it was closed for being idle): start it on its saved session first
        compacting.Add(t.Id);
        UsageChanged?.Invoke(t);
        var starting = s.StartAsync(resume, CancellationToken.None); // the settings are read here, on the UI thread
        _ = Task.Run(async () =>
        {
            var result = await starting.ConfigureAwait(false);
            await OnUi(() =>
            {
                if (result.Success && gauge.Compact("")) return Task.FromResult(true);
                compacting.Remove(t.Id);
                if (sessions.TryGetValue(t.Id, out var current) && ReferenceEquals(current, s))
                {
                    sessions.Remove(t.Id);
                    s.Dispose();
                    SessionsChanged?.Invoke();
                }
                UsageChanged?.Invoke(t);
                return Task.FromResult(true);
            }).ConfigureAwait(false);
        });
        return true;
    }

    public void Stop(ChatThread t)
    {
        if (t.T3 is not null)
        {
            _ = T3.Stop(t);
            return;
        }
        if (preparing.ContainsKey(t.Id))
        {
            EndSession(t);
            return;
        }
        if (finishing.TryGetValue(t.Id, out var closing))
        {
            // the answer is in: a stop at the question about saving its files is a no to it, as the card's own; while its
            // files are only being collected (no question) there is nothing left to stop
            if (closing.SaveAsk is { } id && closing.Answer.Asks.Find(a => a.RequestId == id) is { } ask) Answer(t, ask, false);
            return;
        }
        if (sessions.TryGetValue(t.Id, out var s)) s.Interrupt();
    }

    /// A question and its answer that ran without a session (a scheduled 내 AI 명령), added to the conversation `id`, or to
    /// a new one (`title`, `model`) when that is gone or busy. Its session is forgotten, so the next message starts a fresh
    /// one that is given the conversation so far, this answer included, on the account it was held on.
    public ChatThread Record(string? id, string title, string model, string asked, string answer, bool error)
    {
        var t = id is null ? null : Threads.Find(x => x.Id == id);
        if (t is null || t.Busy || preparing.ContainsKey(t.Id) || finishing.ContainsKey(t.Id) || !t.TryLoad())
        {
            t = New();
            t.Model = model;
            t.Effort = AiModels.DefaultEffort(model);
            t.Title = title;
        }
        else if (sessions.ContainsKey(t.Id)) EndSession(t);
        t.ForgetSession();
        t.T3LastReply = t.T3ProjectKey = null;
        t.T3ModelPicked = false;
        t.T3Options = t.T3Observed = null;
        long now = Now;
        t.Messages.Add(new ChatMessage { Role = "user", Text = asked, Sent = asked, At = now });
        t.Messages.Add(new ChatMessage { Role = "assistant", Text = answer, Error = error, At = now });
        Touch(t);
        Updated?.Invoke(t);
        return t;
    }

    public void Delete(ChatThread t)
    {
        T3.ForgetOwner(t);
        Task previousDelete = WhenDeleted(t);
        CancelPreparation(t);
        CancelFinish(t);
        Task output = WhenFinished(t);
        Task<bool> jsonDeleted = store.Delete(Path.Combine(dir, t.Id + ".json"));
        Task preparation = retiredPreparations.Remove(t.Id, out var retired) ? Task.WhenAll(retired) : Task.CompletedTask;
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string folder = ThreadFiles(t);
        CancelPreStart(t);
        bool removed = sessions.Remove(t.Id, out var s);
        bool omp = t.SessionProvider == "omp" || s is OmpSession;
        string? ompSession = t.SessionProvider == "omp" ? t.SessionId : null;
        foreach (string id in deletingFiles.Where(pair => pair.Value.IsCompleted).Select(pair => pair.Key).ToList()) deletingFiles.Remove(id);
        deletingFiles[t.Id] = Task.Run(async () =>
        {
            await previousDelete.ConfigureAwait(false);
            await preparation.ConfigureAwait(false);
            await output.ConfigureAwait(false);
            await released.Task.ConfigureAwait(false);
            // A failed deletion leaves the conversation on disk. It still needs its session and attachments.
            if (!await jsonDeleted.ConfigureAwait(false)) return;
            if (omp)
            {
                // The process holds its working folder until it exits.
                if (s is not null) await s.Closed.ConfigureAwait(false);
                if (ompSession is not null) OmpCli.DeleteSession(ompSession);
                OmpMcp.Forget(t.Id);
            }
            // a Claude CLI runs in the folder: until its process has ended (Dispose gives it 3 s) the folder can't go
            for (int tries = 1; ; tries++)
            {
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, true);
                    break;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (tries == 6)
                    {
                        Log.Error("delete chat files", e);
                        break;
                    }
                    await Task.Delay(1000).ConfigureAwait(false);
                }
            }
        });
        Threads.Remove(t);
        leads.Remove(t.Id);
        turnStarted.Remove(t.Id);
        usages.Remove(t.Id);
        compacting.Remove(t.Id);
        runsOn.Remove(t.Id);
        if (s is T3Session { Busy: true } remote) remote.Interrupt(); // else T3 would go on with a conversation that is gone
        try { s?.Dispose(); }
        finally { released.TrySetResult(); }
        if (removed) SessionsChanged?.Invoke();
    }

    private void Touch(ChatThread t)
    {
        t.Updated = Now;
        bool added = !Threads.Remove(t); // its first message (Send), or a recorded answer in a new conversation (Record)
        Threads.Insert(0, t);
        Save(t);
        // keep the newest 100 conversations outside groups (one put in a group stays until it is deleted): only one new to
        // the list makes room, in the oldest one's place, so ones that came out of a group (deleted, or taken or dragged
        // out of it) stay past the cap rather than going with the next message
        if (!added || t.Group is not null || Threads.Count(x => x.Group is null) <= 100) return;
        var old = Threads.Last(x => x.Group is null);
        if (!old.Busy) Delete(old);
    }

    /// A conversation went on in T3 thread `threadId`: its line shows after the messages it has now.
    public void HandedOff(ChatThread t, string threadId, string? projectId, string title)
    {
        t.Handoff = new ChatHandoff { ThreadId = threadId, ProjectId = projectId, Title = title, At = t.Messages.Count };
        Save(t);
        Updated?.Invoke(t);
    }

    private void Save(ChatThread t)
    {
        // A T3 mirror is never a local chat. Ignoring its T3 reference in JSON would still save the messages.
        if (t.T3 is not null || t.MessageCount == 0) return;
        store.Save(Path.Combine(dir, t.Id + ".json"), t.ForSave());
    }

    public Task<bool> FlushAsync() => store.FlushAsync();
    public void Flush() => store.FlushAsync().GetAwaiter().GetResult();
    internal bool RetryWrites() => store.FlushAsync(retryWrites: true).GetAwaiter().GetResult();

    /// A pre-start has its own deadline. A session set to stay open needs no clock until the setting changes.
    private void WatchIdle()
    {
        bool needed = !shutdown && sessions.Count > warm.Count;
        if (watchingIdle == needed) return;
        watchingIdle = needed;
        if (needed) Settings.Saved += FollowIdle;
        else Settings.Saved -= FollowIdle;
        FollowIdle();
    }

    private void FollowIdle()
    {
        if (!ui.CheckAccess())
        {
            ui.BeginInvoke(FollowIdle);
            return;
        }
        idle.IsEnabled = watchingIdle && Settings.Current.AiIdleMinutes > 0;
    }

    private void ReapIdle()
    {
        int before = sessions.Count, idleMinutes = Settings.Current.AiIdleMinutes;
        foreach (var (id, s) in sessions.ToList())
            if (idleMinutes > 0 && !preparing.ContainsKey(id) && !warm.ContainsKey(id) && !s.Busy && DateTime.UtcNow - s.LastUsed > TimeSpan.FromMinutes(idleMinutes))
            {
                s.Dispose();
                sessions.Remove(id);
            }
        if (sessions.Count != before) SessionsChanged?.Invoke();
    }

    public void Shutdown(bool save = true)
    {
        if (shutdown) return;
        shutdown = true;
        WatchIdle();
        T3.Shutdown();
        StopPreStart();
        foreach (var pending in preparing.Values) _ = pending.Cancellation.CancelAsync();
        preparing.Clear();
        foreach (var pending in finishing.Values) _ = pending.Cancellation.CancelAsync();
        finishing.Clear();
        var inT3 = sessions.Where(pair => pair.Value is T3Session { Running: true }).Select(pair => pair.Key).ToHashSet(); // answered on without Bloom
        foreach (var s in sessions.Values) s.Dispose();
        sessions.Clear();
        if (save)
        {
            foreach (var t in Threads.ToArray())
                if (t.Busy)
                {
                    if (leads.Remove(t.Id, out var lead)) t.Messages[^1].Text += lead.Flush();
                    Complete(t, t.Messages[^1], false, inT3.Contains(t.Id) ? AiErrors.LeftInT3 : AiErrors.Stopped);
                }
        }
        store.CloseAsync(retryWrites: save).GetAwaiter().GetResult(); // explicit shutdown durability; the store worker never calls the UI
    }
}
