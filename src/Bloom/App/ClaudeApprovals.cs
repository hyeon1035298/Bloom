using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// Bloom's side of Claude Code's approval hook (ClaudeApprovalHook, 설정 > 알림 > 알림 카드에서 승인): each request comes
/// over the pipe and becomes a card with 허용 · 거절 · 터미널에서 답하기 (Notices), or for AskUserQuestion its questions to
/// answer on the card (CardQuestions). The terminal keeps its own question —
/// Bloom answers nothing — when the switch is off, the session is a program's run (`claude -p`), its window is in front,
/// no card can show (알림 off, a full-screen app), or the user goes to the terminal (the card, its button, or the window
/// brought to the front). A card goes when Claude Code stops waiting (the hook ended). With the Run Card add-on
/// connected and taking requests (RunCardLink), its card asks first and Bloom's own only when it can't.
internal static class ClaudeApprovals
{
    private static readonly UTF8Encoding Utf8 = new(false);

    /// The longest request the hook may send (bytes): Claude Code's whole hook input as a JSON string inside the
    /// request, so a tool's input escaped twice (a Write of a large file among them), with room to spare. A longer one
    /// closes the connection, and the terminal asks.
    internal const int MaxLine = 32 * 1024 * 1024;

    private static readonly TimeSpan RunCardShownWait = TimeSpan.FromSeconds(1.5); // the add-on says shown or none in this time, else Bloom's card asks
    private static readonly Dictionary<TaskCompletionSource<string>, IntPtr> open = new(); // requests and their terminal windows (UI thread)
    private static DispatcherTimer? front;
    private static Dispatcher? ui;
    private static bool listening;

    /// Host, once: listens while the switch is on, and points the hook at this Bloom (a new install folder, settings
    /// brought from another PC).
    public static void Start(Dispatcher dispatcher)
    {
        ui = dispatcher;
        Apply();
        if (Settings.Current.NoticeApprove) _ = Task.Run(ClaudeHooks.Follow);
    }

    /// The switch changed: listening starts with the first "on"; from then on the switch decides each answer, and
    /// turned off, the cards waiting now leave their question to the terminal.
    public static void Apply()
    {
        if (!Settings.Current.NoticeApprove)
        {
            CancelOpen();
            return;
        }
        if (ui is null || listening) return;
        listening = true;
        _ = Task.Run(() => PipeHost.Accept(ClaudeApprovalHook.Pipe, "approval pipe", pipe => _ = Task.Run(() => Serve(pipe)), CancellationToken.None));
    }

    /// Both the master switch and the approval switch return all outstanding requests to the terminal.
    internal static void CancelOpen()
    {
        foreach (var waiting in open.Keys.ToList()) waiting.TrySetResult("");
    }

    /// One hook run: its request in, the answer out ("allow", "deny", "answers:{…}" for AskUserQuestion, or an empty
    /// line: the terminal asks).
    internal static async Task Serve(NamedPipeServerStream pipe)
    {
        using (pipe)
        {
            try
            {
                var reader = new BoundedLineReader(pipe, MaxLine);
                using var writer = new StreamWriter(pipe, Utf8) { AutoFlush = true, NewLine = "\n" };
                string answer = "";
                if (await reader.ReadLineAsync(CancellationToken.None) is { } line && Request.Parse(line) is { } r && Session(r) is { Interactive: true } s)
                {
                    var ended = reader.ReadLineAsync(CancellationToken.None).AsTask(); // the hook's end (Claude Code stopped waiting) closes the pipe
                    string? about = AgentText.Title(s.Name) ?? Folder(r.Cwd ?? s.Cwd);
                    answer = await ui!.InvokeAsync(() => Ask(r, about, ended)).Task.Unwrap();
                }
                await writer.WriteLineAsync(answer);
            }
            catch (IOException)
            {
                /* Claude Code stopped waiting, or its request was longer than one may be */
            }
        }
    }

    /// The asking Claude Code's session file: in the Claude Code folder its transcript is in (a session started with
    /// its own CLAUDE_CONFIG_DIR), else in Bloom's. A known folder is the only one looked in: Bloom's may hold a stale
    /// file for the same, reused pid.
    private static (bool Interactive, string? Name, string? Cwd)? Session(Request r) =>
        r.Home is { } home ? ClaudeWatch.Session(r.Pid, home) : ClaudeWatch.Session(r.Pid);

    /// On the UI thread: the card, and what the user picks on it. A request the card can't show whole goes to the
    /// terminal: nothing the user allows stays out of sight.
    private static async Task<string> Ask(Request r, string? about, Task<string?> ended)
    {
        if (!Enabled() || !r.Fits) return "";
        IntPtr window = await SessionWindow.Locate(r.Pid);
        if (!Enabled() || (window != IntPtr.Zero && Win32.GetForegroundWindow() == window)) return "";
        bool Enabled() => Settings.Current.Notices && Settings.Current.NoticeApprove && !ended.IsCompleted;
        if (!RunCardLink.Approvals && !Notices.CardsAllowed) return "";
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Terminal()
        {
            if (answer.TrySetResult("") && window != IntPtr.Zero) OpenWindows.Switch(window);
        }
        string key = "approve:" + Guid.NewGuid().ToString("N"), session = "claude:" + r.Session;
        var decline = (Tr("거절", "Deny"), (Action)(() => answer.TrySetResult("deny")));
        var terminal = (Tr("터미널에서 답하기", "Answer in Terminal"), (Action)Terminal);
        // AskUserQuestion: its questions and choices to pick from, in place of 허용
        var card = r.Questions is { } questions
            ? new Notice("waiting", "Claude Code", questions.Count == 1 ? Tr("Claude의 질문", "Question from Claude") : Tr($"Claude의 질문 {questions.Count}개", $"{questions.Count} Questions from Claude"), about, key,
                Click: Terminal, Gone: () => answer.TrySetResult(""), Buttons: new[] { terminal, decline }, Body: r.Body, State: Ui.WaitTone.Reply,
                Questions: new CardQuestions(questions, given => answer.TrySetResult(ClaudeApprovalHook.Answers + JsonSerializer.Serialize(given))))
            : new Notice("waiting", "Claude Code", r.Tool, about, key, Click: Terminal, Gone: () => answer.TrySetResult(""),
                Buttons: new[] { terminal, decline }, ActionText: Tr("허용", "Allow"), Action: () => answer.TrySetResult("allow"), Body: r.Body, State: Ui.WaitTone.Approval);
        Front(window, answer);
        try
        {
            Notices.BeginApproval(session, card);
            if (RunCardLink.Approvals && await OnRunCard(r, window, ended, answer.Task) is { } given) return given;
            if (!Enabled() || answer.Task.IsCompleted || !Notices.Approval(card)) return "";
            await Task.WhenAny((Task)answer.Task, ended);
            return Enabled() && answer.Task.IsCompletedSuccessfully ? answer.Task.Result : "";
        }
        finally
        {
            Closed(answer);
            Notices.Approved(session, key);
        }
    }

    /// Null hands the request to Bloom; an empty answer leaves it in the terminal. A switch, focus change or
    /// closed hook wins over a late reply. A request cannot have two active cards.
    private static async Task<string?> OnRunCard(Request r, IntPtr window, Task<string?> ended, Task<string> stopped)
    {
        if (RunCardLink.Ask(r) is not { } ask) return null;
        try
        {
            var first = await Task.WhenAny(ask.Shown, Task.Delay(RunCardShownWait), ended, stopped);
            if (first == ask.Shown && ask.Shown.Result) await Task.WhenAny((Task)ask.Answered, ended, stopped);
            if (stopped.IsCompleted || ended.IsCompleted || !Settings.Current.Notices || !Settings.Current.NoticeApprove) return "";
            if (first != ask.Shown || !ask.Shown.Result || !RunCardLink.Owns(ask) ||
                !ask.Answered.IsCompleted || ask.Answered.Result is not { } answer) return null;
            if (answer != RunCardProtocol.Terminal) return answer;
            if (window != IntPtr.Zero) OpenWindows.Switch(window);
            return "";
        }
        finally
        {
            ask.Cancel();
        }
    }

    /// A terminal brought to the front asks there instead. All requests see the same foreground window;
    /// a session with no terminal window needs no clock at all.
    private static void Front(IntPtr window, TaskCompletionSource<string> answer)
    {
        open.Add(answer, window);
        if (window == IntPtr.Zero || front is not null) return;
        front = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        front.Tick += (_, _) =>
        {
            var focused = Win32.GetForegroundWindow();
            if (focused == IntPtr.Zero) return;
            foreach (var (waiting, terminal) in open)
                if (terminal == focused) waiting.TrySetResult("");
        };
        front.Start();
    }

    private static void Closed(TaskCompletionSource<string> answer)
    {
        open.Remove(answer);
        if (front is null || open.Values.Any(w => w != IntPtr.Zero)) return;
        front.Stop();
        front = null;
    }

    private static string? Folder(string? path) => string.IsNullOrEmpty(path) ? null : Path.GetFileName(path.TrimEnd('\\', '/'));

    /// What the hook carried: the Claude Code process that asks, its session, the tool, the whole of what it would do
    /// (Body: every field of the call as "name: value", made visible by ToolText so no control or format character and no
    /// line separator but \n is left in it) and its folder.
    internal sealed record Request(int Pid, string Session, string Tool, string Body, string? Cwd)
    {
        public const int MaxLines = 8, MaxChars = 600;

        /// The Claude Code folder the session keeps its files in, from the transcript's path (ClaudeWatch.HomeOf); null
        /// when the hook didn't say or the path isn't of that shape.
        public string? Home { get; init; }

        /// AskUserQuestion's questions, when the card can show them as choices (CardQuestions.Parse); null otherwise.
        public IReadOnlyList<CardQuestion>? Questions { get; init; }

        /// The whole request fits on a card: questions are shown whole as their choices.
        public bool Fits => Questions is not null || (Body.Length <= MaxChars && ToolText.Lines(Body) <= MaxLines);

        /// {"pid": n, "input": "<the hook's JSON>"} → the request; null for anything else.
        public static Request? Parse(string line)
        {
            try
            {
                using var outer = JsonDocument.Parse(line);
                var o = outer.RootElement;
                if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("pid", out var p) || !p.TryGetInt32(out int pid)
                    || !o.TryGetProperty("input", out var i) || i.ValueKind != JsonValueKind.String) return null;
                using var doc = JsonDocument.Parse(i.GetString()!);
                var r = doc.RootElement;
                if (r.ValueKind != JsonValueKind.Object) return null;
                var lines = new List<string>();
                if (r.TryGetProperty("tool_input", out var input))
                {
                    if (input.ValueKind != JsonValueKind.Object) lines.Add(input.GetRawText());
                    else
                        foreach (var field in input.EnumerateObject()) // each under its name: a description can't pass for the command
                            lines.Add($"{field.Name}: {(field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : field.Value.GetRawText())}");
                }
                string tool = Str(r, "tool_name") ?? "?";
                var questions = tool == "AskUserQuestion" && r.TryGetProperty("tool_input", out var asked) ? CardQuestions.Parse(asked) : null;
                if (questions is not null) // the questions in words, for the log and the tooltip (the card shows them as choices)
                    lines = questions.Select(q => (q.Header.Length > 0 ? $"[{q.Header}] " : "") + q.Text + "\n" + string.Join("\n", q.Choices.Select(c => "· " + c.Label))).ToList();
                string body = ToolText.Visible(string.Join("\n", lines)).Trim();
                return new Request(pid, Str(r, "session_id") ?? "", tool, body, Str(r, "cwd")) { Questions = questions, Home = ClaudeWatch.HomeOf(Str(r, "transcript_path")) };
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
