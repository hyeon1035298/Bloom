using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// A floating card. Tool, State and Time are separate words below its title. The inbox keeps one searchable name.
/// A keyed card stays until its wait ends. Gone also runs when it leaves without an answer, so the terminal can ask.
/// Body is shown in full before approval. Questions take its place and send all answers together. A T3 turn can have
/// a reply field. Buttons are its other choices; Action is the one step in an approval's accent.
internal sealed record Notice(string Kind, string Tool, string Title, string? Detail, string? Key = null, string? ActionText = null, Action? Action = null, Action? Click = null,
    Action? Gone = null, IReadOnlyList<(string Text, Action Run)>? Buttons = null, string? Body = null, bool Sample = false, CardQuestions? Questions = null,
    string? Badge = null, Func<string, Task<(bool Ok, string Note)>>? Reply = null, NoticePicture? Picture = null, char? Mark = null, string? Tip = null, string State = "", string? Time = null)
{
    public string LogHead => State.Length == 0 ? Tool : Tool.Length == 0 ? State : $"{Tool}, {State}";

    /// The inbox says Open, not the name of a button such as Retry.
    public Action? LogOpen => Click ?? Action;
}

/// 알림: Claude Code, Codex, pi and omp turns (진행 중, 작업 완료, 승인 대기) and the plan limits
/// (AiUsage — 한도 임박 · 소진, 한도 복구) as cards (NoticeWindow) with a sound each (Chimes). Every kind has its switch
/// in 설정 > 알림, and all of it stops with the main one. What is already true when watching starts (a turn already
/// running, a limit already low) is taken in silently, so a restart never repeats old news.
internal static partial class Notices
{
    public static Action? OpenUpdates { get; set; }
    public static Action? UpdateNow { get; set; } // Host.UpdateNow: saved, then the downloaded update goes in
    // 진행 중 waits a moment (quick turns stay quiet; a program's run — a tool checking something — longer), and
    // 작업 완료 needs a turn that took a while
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(4), HeadlessStartDelay = TimeSpan.FromSeconds(15), ShortestDone = TimeSpan.FromSeconds(10);
    private const double LowLeft = 20; // 한도 임박 at this much (%) left
    // Keep reading open logs: a writer can hold a file open without reporting changes. Between turns
    // Windows wakes us; the long tick checks for a new account or a lost subscription.
    private static readonly TimeSpan Brisk = TimeSpan.FromSeconds(2), Calm = TimeSpan.FromSeconds(4), Settling = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Safety = TimeSpan.FromMinutes(1), Saving = TimeSpan.FromMinutes(2), Burst = TimeSpan.FromMilliseconds(150);

    private static readonly ClaudeWatch claude = new();
    private static readonly CodexWatch codex = new();
    private static readonly PiWatch pi = new();
    // A failed pi or omp turn leaves the active list and may resume with the same start time.
    // Keep only receipts for popups actually shown, not prompts, titles or task objects.
    private const int RecentStarts = 256;
    private static readonly Queue<(string Key, DateTime Since)> announced = new();
    private static readonly List<(AgentTask Turn, TimeSpan Took)> finished = new(); // collected during one Poll, consumed on the UI thread
    private static int watchVersion;
    private static readonly Dictionary<string, DispatcherTimer> starting = new(); // 진행 중 waits a moment: quick turns stay quiet
    private static readonly Dictionary<string, (int level, DateTime? resets)> levels = new(); // account|limit → 0 fine, 1 low, 2 used up
    private static readonly Dictionary<string, int> approving = new(); // a session's key → its approval cards open now (ClaudeApprovals)
    private static Dictionary<string, AgentTask> last = new();
    private static DispatcherTimer? tick;
    private static SessionChanges? listening;
    private static long lookAt, probeAt;
    private static bool signalled;
    private static NoticeWindow? window;
    private static bool first = true, polling, holding;
    private static DateTime lastChange; // a turn changed or a write woke the reader (UTC)
    private static bool limitsDirty = true;
    private static DateTime nextReset = DateTime.MaxValue; // the soonest reset ahead: a passed one reads as 0 % from then

    /// QA measuring runs: cards stay off-screen and make no sound.
    public static bool Quiet;

    /// One clock for session reads, new usage numbers and the next reset.
    public static void Start(Dispatcher ui)
    {
        claude.Finished += (t, took) => finished.Add((t, took));
        codex.Finished += (t, took) => finished.Add((t, took));
        pi.Finished += (t, took) => finished.Add((t, took));
        AiUsage.Updated += () => ui.BeginInvoke(() =>
        {
            limitsDirty = true;
            if (!first) Arm();
        });
        Native.SystemEffects.ClockChanged += Wake;
        ui.ShutdownStarted += (_, _) =>
        {
            Native.SystemEffects.ClockChanged -= Wake;
            StopWatching();
        };
        tick = new DispatcherTimer(DispatcherPriority.Background, ui);
        tick.Tick += async (_, _) => await Look();
        Apply();
    }

    /// The main switch changed (설정 > 알림): watching runs only while it is on; turned off, everything is forgotten.
    public static void Apply()
    {
        if (tick is null) return;
        if (Settings.Current.Notices)
        {
            lookAt = Environment.TickCount64 + (long)Brisk.TotalMilliseconds;
            Arm();
            return;
        }
        StopWatching();
        ClaudeApprovals.CancelOpen();
        waits.Clear();
        foreach (var t in starting.Values) t.Stop();
        starting.Clear();
        announced.Clear();
        levels.Clear();
        limitsDirty = true; // on again: what is true then is taken in silently
        last = new();
        first = true;
        window?.Clear();
        NoticeLog.SettleAll();
        ActiveChanged?.Invoke();
    }

    private static void StopWatching()
    {
        watchVersion++;
        tick?.Stop();
        listening?.Dispose();
        listening = null;
        signalled = false;
    }

    private static void Wake()
    {
        if (!Settings.Current.Notices || signalled) return;
        signalled = true;
        lookAt = Math.Min(lookAt, Environment.TickCount64 + (long)Burst.TotalMilliseconds);
        Arm();
    }

    private static void Arm()
    {
        if (tick is null || polling || !Settings.Current.Notices || tick.Dispatcher.HasShutdownStarted) return;
        double wait = Math.Min(lookAt, listening is null ? long.MaxValue : probeAt) - Environment.TickCount64;
        if (!first) wait = limitsDirty ? 1 : Math.Min(wait, (nextReset - DateTime.Now).TotalMilliseconds);
        tick.Interval = TimeSpan.FromMilliseconds(Math.Max(1, wait));
        tick.Start();
    }

    /// 미리 보기 (설정 > 알림, and after a position or size change): a made-up card of each kind switched on, in place of
    /// the made-up ones shown before; real cards on screen stay.
    public static void Preview(bool one = false)
    {
        var s = Settings.Current;
        var all = new (bool on, Notice n)[]
        {
            (s.NoticeStart, new Notice("start", "Claude Code", Tr("알림 미리 보기", "Notification Preview"), Tr("현재 작업 표시", "Shows current task"), Sample: true, State: TaskTone.Running)),
            (s.NoticeDone, new Notice("done", "Codex", Tr("알림 미리 보기", "Notification Preview"), null, Sample: true, State: TaskTone.Done, Time: Tr("소요 시간 3분", "Duration: 3m"))),
            (s.NoticeWaiting, new Notice("waiting", "Claude Code", Tr("알림 미리 보기", "Notification Preview"), Tr("승인 대기 중, 클릭하면 세션으로 이동합니다", "Waiting for approval. Click to open session"), Click: () => { }, Sample: true, State: WaitTone.Approval)), // no session behind a preview: the click only closes it
            (s.NoticeLimit, new Notice("limit", "Claude", Tr("주간 한도 18% 남음", "18% of weekly limit remaining"), null, Sample: true, State: Tr("한도 임박", "Limit almost reached"), Time: Tr("2일 뒤 초기화", "Resets in 2 days"))),
            (s.NoticeWindows, new Notice("windows", Tr("메일", "Mail"), Tr("알림 미리 보기", "Notification Preview"), Tr("다른 앱의 Windows 알림, 클릭하면 알림 센터가 열립니다", "Windows notifications from other apps. Click to open Notification Center"), Click: () => { }, Sample: true)),
            (s.NoticeRecover, new Notice("recover", "ChatGPT", Tr("5시간 한도 초기화 완료", "5-hour limit has reset"), null, Sample: true, State: Tr("한도 복구", "Limit reset"))),
        };
        var shown = all.Where(x => x.on).Select(x => x.n).ToList();
        if (shown.Count == 0) shown.Add(all[1].n);
        window?.ClearSamples();
        bool stayed = false;
        foreach (var n in one ? shown.Take(1) : shown) stayed |= Show(n, sound: false, asked: true);
        if (stayed) Chimes.Play(shown[0].Kind);
    }

    /// 직접 옮기기 (설정 > 알림): the cards on screen step out of sight while a card is dragged to its place on the whole
    /// screen (NoticePlacer); kept, a preview card shows there with the cards that were up. `after` runs either way.
    public static void Arrange(Action? after = null)
    {
        holding = true;
        window?.Hold(true);
        NoticePlacer.Open(kept =>
        {
            holding = false;
            window?.Hold(false);
            if (kept) Preview(one: true);
            after?.Invoke();
        });
    }

    /// A card may show now: 알림 is on and Windows doesn't say it's not the time (QA runs: always). The Run Card add-on
    /// needs only 알림 on (ClaudeApprovals): it hides for a full-screen app on its own monitor and hands the requests back,
    /// where Windows' answer covers every monitor (a video full screen on another one says busy too).
    public static bool CardsAllowed => Settings.Current.Notices && (Quiet || !UserBusy());

    private static bool SameTurn(AgentTask a, AgentTask b) =>
        a.Since == b.Since && (a.Pid is null || b.Pid is null || a.Pid == b.Pid);

    /// Windows says now is not the time: the PC is locked, or a full-screen app, game or presentation is in front.
    private static bool UserBusy() => Native.Win32.SHQueryUserNotificationState(out int state) == 0 && state is >= 1 and <= 4;

    private static async Task Look()
    {
        if (tick is null || polling) return;
        tick.Stop();
        polling = true;
        int version = watchVersion;
        SessionChanges? next = null;
        try
        {
            if (!first && (limitsDirty || DateTime.Now >= nextReset)) Limits();
            if (Environment.TickCount64 < lookAt)
            {
                if (listening is null || Environment.TickCount64 < probeAt) return;
                probeAt = Environment.TickCount64 + (long)Calm.TotalMilliseconds;
                bool changed = await Task.Run(() => codex.HasWrites() || pi.HasWrites());
                if (version != watchVersion || !Settings.Current.Notices) return;
                if (probeAt <= Environment.TickCount64) probeAt = Environment.TickCount64 + (long)Calm.TotalMilliseconds;
                if (!changed) return;
                signalled = true;
            }
            listening?.Dispose();
            listening = null;
            bool discover = signalled;
            signalled = false;
            // Even a stream of writes to ignored logs must not keep rearming the watchers.
            if (discover) lastChange = DateTime.UtcNow;
            bool quiet = last.Count == 0 && DateTime.UtcNow - lastChange >= Settling;
            if (quiet)
            {
                var ui = tick.Dispatcher;
                next = new SessionChanges(() => ui.BeginInvoke(() => { if (version == watchVersion) Wake(); }));
            }
            long started = Environment.TickCount64;
            lookAt = started + (long)Brisk.TotalMilliseconds;
            var now = await Task.Run(() =>
            {
                var list = claude.Poll(next);
                list.AddRange(codex.Poll(next, discover));
                list.AddRange(pi.Poll(next, discover));
                return list;
            });
            if (version != watchVersion || !Settings.Current.Notices) return;
            if (!first)
                foreach (var (turn, took) in finished) Done(turn, took, version);
            Compare(now);
            if (limitsDirty || DateTime.Now >= nextReset) Limits();
            if (!signalled && last.Count == 0 && quiet)
            {
                var wait = Calm;
                if (next is { Ready: true })
                {
                    listening = next;
                    next = null;
                    probeAt = codex.HasLogs || pi.HasLogs ? Math.Max(started + (long)Calm.TotalMilliseconds, Environment.TickCount64 + 1) : long.MaxValue;
                    wait = Native.SystemEffects.SavingPower || UserBusy() ? Saving : Safety;
                    // A newly added account isn't covered by the existing watches. Don't move its
                    // two-minute check back by another quiet interval when a turn just ended.
                    var homes = TimeSpan.FromTicks(Math.Min(pi.UntilHomes.Ticks, Math.Min(claude.UntilHomes.Ticks, codex.UntilHomes.Ticks)));
                    if (homes < wait) wait = homes < Brisk ? Brisk : homes;
                }
                lookAt = started + (long)wait.TotalMilliseconds;
            }
            // A slow or offline folder must not turn the clock into a tight loop.
            if (!signalled && lookAt <= Environment.TickCount64)
                lookAt = Environment.TickCount64 + (long)Brisk.TotalMilliseconds;
        }
        catch (Exception e)
        {
            lookAt = Environment.TickCount64 + (long)Brisk.TotalMilliseconds;
            Log.Error("notices", e);
        }
        finally
        {
            next?.Dispose();
            finished.Clear();
            polling = false;
            Arm();
        }
    }

    /// A turn of a session started or ended, or began or stopped waiting (the AI chat's T3 side reads its thread then:
    /// T3Chats.Wake). Raised where Notices polls (the UI thread).
    public static event Action? TurnsChanged;

    /// The optional AI tasks block reuses this watcher. A hook already has its own row in NoticeLog.Waiting.
    public static event Action? ActiveChanged;
    internal static IEnumerable<AgentTask> HomeTurns => last.Values.Where(t => !approving.ContainsKey(t.Key));

    internal static Action? CurrentWindow(AgentTask task) =>
        Settings.Current.Notices && last.TryGetValue(task.Key, out var now) && SameTurn(task, now) ? Jump(now) : null;

    /// 진행 중 for a turn that is new (after a moment), 승인 대기 for one that started waiting; a wait card goes when it ends.
    private static void Compare(List<AgentTask> tasks)
    {
        if (!first && tasks.Count == 0 && last.Count == 0) return; // nothing ran and nothing runs: nothing to compare
        // A T3-off lookup may complete inline. Publish this poll before starting any asynchronous work.
        var previous = last;
        last = tasks.ToDictionary(t => t.Key);
        bool changed = !first && previous.Count != last.Count;
        bool updated = first && last.Count > 0;
        foreach (var t in tasks)
        {
            previous.TryGetValue(t.Key, out var before);
            if (before is null || before.Title != t.Title || before.Pid != t.Pid || before.Since != t.Since) updated = true;
            if (before is not null && !SameTurn(before, t))
            {
                Cancel(t.Key);
                Settled(t.Key);
                before = null;
            }
            if (!first && before?.Waiting != t.Waiting) changed = true;
            if (!first && before is null && !t.Waiting) Starting(t);
            if (t.Waiting && before?.Waiting != true)
            {
                Cancel(t.Key);
                if (!first && !approving.ContainsKey(t.Key)) BeginWait(t);
            }
            else if (!t.Waiting && before?.Waiting == true) Settled(t.Key);
            else if (t.Waiting && before!.Wants != t.Wants && !approving.ContainsKey(t.Key))
            {
                // one yes was given and the next is asked for between two looks: a card of its own, for what it asks now
                Settled(t.Key);
                BeginWait(t);
            }
            else if (t.Waiting && waits.TryGetValue(t.Key, out var pending)) _ = RouteWait(pending);
        }
        foreach (var key in previous.Keys.Where(k => !last.ContainsKey(k)))
        {
            Cancel(key);
            Settled(key);
        }
        if (changed) lastChange = DateTime.UtcNow;
        first = false;
        if (changed) TurnsChanged?.Invoke();
        if (changed || updated) ActiveChanged?.Invoke();
    }

    /// A wait (or the turn) ended: its card goes, and 알림 센터's waiting line with it.
    private static void Settled(string key)
    {
        waits.Remove(key);
        window?.Remove(key);
        NoticeLog.Settle(key);
    }

    private static void Starting(AgentTask t)
    {
        if (!Settings.Current.NoticeStart || tick is null) return;
        int version = watchVersion;
        var wait = new DispatcherTimer(DispatcherPriority.Background, tick.Dispatcher) { Interval = t.Headless ? HeadlessStartDelay : StartDelay };
        wait.Tick += async (_, _) =>
        {
            if (starting.GetValueOrDefault(t.Key) != wait) return;
            Cancel(t.Key);
            if (!Still(t, version, out _)) return;
            string? t3 = await T3Session(t.Key);
            if (!Still(t, version, out var now)) return;
            var n = new Notice("start", now.Tool, now.Title, now.Prompt is { } p ? $"“{p}”" : null, Click: Jump(now), State: TaskTone.Running);
            if (Show(t3 is null ? n : n with { Badge = "T3", Reply = words => Said(t3, words), Buttons = T3Buttons(now, t3) }))
                RememberStart(now);
        };
        starting[t.Key] = wait;
        wait.Start();
    }

    private static void RememberStart(AgentTask t)
    {
        if (t.Tool is not (PiFolder.Pi or PiFolder.Omp)) return;
        if (announced.Count == RecentStarts) announced.Dequeue();
        announced.Enqueue((t.Key, t.Since));
    }

    private static bool Still(AgentTask t, int version, out AgentTask now) =>
        last.TryGetValue(t.Key, out now!) && ProgressAllowed(version) && Settings.Current.NoticeStart
        && SameTurn(t, now) && !now.Waiting && !approving.ContainsKey(t.Key)
        && !announced.Contains((t.Key, t.Since));

    // One source of progress while the card host is ready, including folded and headless turns.
    // A wait still needs a receipt for that exact turn, so a question is never lost.
    private static bool ProgressAllowed(int version) =>
        version == watchVersion && Settings.Current.Notices && !RunCardLink.CanConfirm;

    // ---- a session T3 Code runs: words, answers and 정지 on its cards (T3Agent; 설정 > AI 'T3 Code 연결') ----

    /// The session of the turn `key` when T3 runs it and takes words through Bloom; null otherwise (looked up off the
    /// UI thread: T3's state file is read).
    private static async Task<string?> T3Session(string key)
    {
        if (!Settings.Current.T3Link || TaskbarChat.Session(key)?.session is not { Length: > 0 } session) return null; // off: the card at once
        try
        {
            return await Task.Run(() => T3Agent.Can(session)) ? session : null;
        }
        catch (Exception e)
        {
            Log.Error("notice t3", e);
            return null;
        }
    }

    /// A T3 card's buttons: 정지 (its turn interrupted; a card says so when it couldn't be) and T3에서 열기.
    private static List<(string Text, Action Run)> T3Buttons(AgentTask t, string session) =>
    [
        (Tr("정지", "Stop"), () => _ = StopT3(t, session)),
        (Tr("T3에서 열기", "Open in T3"), () => ToSession(session, null)),
    ];

    private static async Task StopT3(AgentTask t, string session)
    {
        var stopped = await Task.Run(() => T3Agent.Stop(session, CancellationToken.None));
        if (!stopped.Ok)
            Result(false, Head(t.Tool, Tr("정지", "Stop")), t.Title, StopNote(stopped));
    }

    /// Why a T3 stop didn't go, as a card or the AI chat says it: T3 not running, a view-only or unchecked thread
    /// (SentNote's words), else that it couldn't.
    internal static string StopNote(T3Agent.Sent stopped) => stopped.How switch
    {
        "t3-off" => Tr("T3가 꺼져 있어 중단하지 못했습니다", "Could not stop because T3 is not running"),
        T3Agent.ViewOnly or T3Agent.Unchecked => SentNote(stopped),
        _ => Tr("중단하지 못했습니다", "Could not stop"),
    };

    /// Words typed on a T3 card into its thread, and how they went as the card says it (the Run Card's words).
    private static async Task<(bool Ok, string Note)> Said(string session, string words)
    {
        var sent = await Task.Run(() => T3Agent.Say(session, words, null, CancellationToken.None));
        return (sent.Ok, SentNote(sent));
    }

    internal static string SentNote(T3Agent.Sent sent) => sent.Ok
        ? sent.How switch
        {
            "answered" => Tr("질문에 답변했습니다", "Answered the question"),
            "steered" => Tr("현재 턴에 전달했습니다", "Sent to the current turn"),
            "started" => Tr("보냈습니다", "Sent"),
            _ => Tr("다음 턴으로 보냈습니다", "Queued for the next turn"),
        }
        : sent.How switch
        {
            "t3-off" => Tr("T3가 꺼져 있어 보내지 못했습니다", "Could not send because T3 is not running"),
            "no-thread" => Tr("T3에서 이 세션을 찾을 수 없습니다", "Could not find this session in T3"),
            "no-question" => Tr("이미 종료된 질문입니다", "This question has already ended"),
            T3Agent.NewQuestion => T3Chats.QuestionChanged,
            T3Agent.ViewOnly => T3Threads.ViewOnlyNote,
            T3Agent.Unchecked => T3Threads.UncheckedNote,
            _ => Tr("보내지 못했습니다", "Could not send"),
        };

    private static void Cancel(string key)
    {
        if (starting.Remove(key, out var t)) t.Stop();
    }

    private static void Done(AgentTask t, TimeSpan took, int version)
    {
        Cancel(t.Key);
        Settled(t.Key);
        if (!Settings.Current.Notices || took < ShortestDone) return;
        var n = new Notice("done", t.Tool, t.Title, null, Click: Jump(t), State: TaskTone.Done, Time: Tr($"소요 시간 {Span(took)}", $"Duration: {Span(took)}"));
        NoticeLog.Add(true, Head(t.Tool, Tr("작업 완료", "Completed")), n.Title, n.Time, null, open: n.Click);
        if (ProgressAllowed(version) && Settings.Current.NoticeDone) Show(n);
    }

    /// A 디자인 실험실 run that ended while the AI chat window wasn't in front (ChatWindow): 작업 완료 or 실패 (with the
    /// run's own error) under 작업 완료's switch; a click opens the experiment.
    public static void LabEnded(bool ok, string title, string? error, TimeSpan took, Action open)
    {
        QaResults?.Add((ok ? "✓ " : "✕ ") + title);
        if (!Settings.Current.Notices) return;
        string detail = !ok && error is { Length: > 0 } e ? e : Tr($"소요 시간 {Span(took)}", $"Duration: {Span(took)}");
        Card(Settings.Current.NoticeDone, new Notice(ok ? "done" : "limit", Tr("디자인 실험실", "Design Lab"), title, ok ? null : detail, Click: open, State: ok ? Tr("작업 완료", "Completed") : Tr("실패", "Failed"), Time: ok ? detail : null), ok);
    }

    /// The click of a turn's card: to the window its CLI runs in, or with 카드를 누르면 at 작업표시줄 AI 패널 to its chat
    /// in the taskbar add-on (TaskbarChat), the window while the add-on can't show it. A headless run (a program's
    /// `claude -p`, `codex exec`) has no session window, and a turn whose process isn't known only closes.
    private static Action? Jump(AgentTask t)
    {
        string session = TaskbarChat.Session(t.Key)?.session ?? "";
        int? pid = t.Headless ? null : t.Pid;
        return TaskbarChat.Click(t.Key, pid is not null || T3Threads.Link(session) is not null ? () => ToSession(session, pid) : null);
    }

    /// The Run Card add-on's 열기 on a session's card (RunCardLink): the session's own window, never the taskbar's chat
    /// panel that 카드를 누르면 may pick for Bloom's cards.
    public static void Open(string session, int pid) => ToSession(session, pid > 0 ? pid : null);

    /// A session's own window: its thread in T3 Code when T3 runs it, else the window of the
    /// program behind its process (a terminal, an editor).
    private static void ToSession(string session, int? pid)
    {
        if (T3Threads.Open(session)) return;
        if (pid is { } p) _ = Raise(p);
    }

    private static async Task Raise(int pid)
    {
        try
        {
            await Native.SessionWindow.Raise(pid); // none found: the card just closes
        }
        catch (Exception e)
        {
            Log.Error("notice jump", e);
        }
    }

    /// 한도 임박 at 20 % left, 소진 when used up, 복구 when a low one is back after its reset time (the usage shows a
    /// passed reset as 0 % at once, so this needs no new look).
    private static void Limits()
    {
        limitsDirty = false;
        nextReset = DateTime.MaxValue;
        var s = Settings.Current;
        var all = AiUsage.Accounts;
        var soonest = DateTime.MaxValue;
        foreach (var a in all)
            foreach (var l in a.Shown)
            {
                if (l.Resets is { } resets && resets < soonest) soonest = resets;
                string key = a.Id + "|" + l.Title;
                double left = Math.Max(0, 100 - l.Percent);
                int level = l.Percent >= 99.5 ? 2 : left <= LowLeft ? 1 : 0;
                bool had = levels.TryGetValue(key, out var before);
                levels[key] = (level, l.Resets ?? before.resets);
                if (!had || level == before.level) continue;
                string who = Who(a, all);
                if (level == 0)
                {
                    if (before.resets is { } r && DateTime.Now >= r.AddMinutes(-1))
                        Card(s.NoticeRecover, new Notice("recover", who, Tr($"{l.Title} 한도 초기화 완료", $"{l.Title} limit has reset"), null, State: Tr("한도 복구", "Limit reset")), true);
                    continue;
                }
                if (level < before.level) continue;
                Card(s.NoticeLimit, level == 2
                    ? new Notice("limit", who, Tr($"{l.Title} 한도 소진", $"{l.Title} limit reached"), null, State: Tr("한도 소진", "Limit Reached"), Time: ResetsIn(l))
                    : new Notice("limit", who, Tr($"{l.Title} 한도 {Math.Round(left)}% 남음", $"{Math.Round(left)}% of {l.Title} limit remaining"), null, State: Tr("한도 임박", "Limit almost reached"), Time: ResetsIn(l)), false);
            }
        nextReset = soonest;
    }

    /// A card of a kind with its own switch in 설정 > 알림 (`on`); 알림 센터 keeps it either way (`ok`: how it reads there).
    private static void Card(bool on, Notice n, bool ok)
    {
        NoticeLog.Add(ok, n.LogHead, n.Title, n.Detail ?? n.Time, null, open: n.Click);
        if (on) Show(n);
    }

    /// "40분 뒤 초기화" for a limit whose reset is ahead.
    private static string? ResetsIn(UsageLimit l) => l.Resets is { } at && at > DateTime.Now ? Tr($"{Span(at - DateTime.Now)} 뒤 초기화", $"Resets in {Span(at - DateTime.Now)}") : null;

    /// The account as the cards name it: "Claude Ultra", and whose when one kind has several.
    private static string Who(UsageAccount a, List<UsageAccount> all) => (a.Plan is { Length: > 0 } plan ? $"{a.Name} {plan}" : a.Name) + (AiUsage.Who(a, all) is { } whose ? $", {whose}" : "");

    /// The end of something the user started in Bloom (a hidden 내 명령 script, a chain with skipped lines, a file moved
    /// or copied): shown whether or not 작업 알림 is on, as it answers the user's own action.
    /// `click`: what a click on the card itself does (an AI command's result: its chat). `keep`: 알림 센터 keeps it too
    /// (내 명령's results, with the chat `thread` an AI command's answer went into). False when no card could show (Done).
    /// A neutral result (ok null) invites another try without sounding a failure. In 조용한 시간 one that is kept waits in
    /// 알림 센터; the others show, as nothing else tells them.
    public static bool Result(bool? ok, string head, string title, string? detail, string? actionText = null, Action? action = null, Action? click = null, bool keep = false, string? thread = null)
    {
        QaResults?.Add((ok switch { true => "✓ ", false => "✕ ", null => "" }) + title + (detail is null ? "" : ", " + detail));
        string kind = ok switch { true => "done", false => "limit", null => "neutral" };
        var card = new Notice(kind, head, title, detail, ActionText: actionText, Action: action, Click: click);
        if (keep) NoticeLog.Add(ok != false, head, title, detail, thread, open: thread is null ? card.LogOpen : null);
        return Show(card, sound: ok.HasValue, answers: !keep);
    }

    /// QA runs (`--qa-set datawipe`): the result cards' lines, in order.
    internal static List<string>? QaResults;

    /// QA runs: the cards shown now, as a picture.
    internal static void CaptureForQa(string file) => window?.Capture(file);

    /// QA runs, where nothing is watched: these are the turns the home shows.
    internal static void TurnsForQa(params AgentTask[] turns) => last = turns.ToDictionary(t => t.Key);

    /// A new Bloom is downloaded (Updates): it goes in at the next start, or now with 다시 시작해서 업데이트 (the same as
    /// 설정 > 정보's); a card without a sound.
    public static void UpdateReady(string version)
    {
        var choices = new List<(string Text, Action Run)>();
        if (UpdateNow is { } now) choices.Add((Tr("다시 시작해서 업데이트", "Restart to update"), now));
        if (OpenUpdates is { } open) choices.Add((Tr("업데이트 설정", "Update Settings"), open));
        Show(new Notice("done", Tr("Bloom 업데이트", "Bloom update"), Tr($"새 버전 {version} 다운로드 완료", $"New version {version} downloaded"),
            Tr("다음 실행 시 적용", "Will be applied on next launch"), Buttons: choices), sound: false);
    }

    /// Another app's notification that Windows would have shown as its banner (WindowsToasts): the card, without
    /// Bloom's sound (Windows plays the app's own), and a click opens Windows' notification center.
    public static void Windows(string app, string title, string? detail, Action openCenter)
    {
        if (!Settings.Current.Notices || !Settings.Current.NoticeWindows) return;
        Show(new Notice("windows", app, title, detail, Click: openCenter), sound: false);
    }

    /// A Bloom chat's AI waits for a yes or no while no Bloom window is in front.
    /// Something finished, with buttons under it (화면 녹화: 열기 · 폴더에서 보기). False when no card could show now
    /// (a full-screen app in front): a card meant to show once waits for another time.
    public static bool Done(string head, string title, string? detail, IReadOnlyList<(string Text, Action Run)> buttons)
    {
        QaResults?.Add("✓ " + title + (detail is null ? "" : ", " + detail));
        return Show(new Notice("done", head, title, detail, Buttons: buttons), answers: true);
    }

    /// The end of something the user started, on a card made by who did it (Bloom Lens): as Result, it shows whether or
    /// not 작업 알림 is on, and false means that no card could.
    public static bool Own(Notice n)
    {
        QaResults?.Add((n.Kind == "done" ? "✓ " : "✕ ") + n.Title + (n.Detail is null ? "" : ", " + n.Detail));
        return Show(n, answers: true);
    }

    /// The card goes: one of its buttons did what it was for.
    public static void Drop(Notice n) => window?.Remove(n);

    /// The card says something else, in its place.
    public static void Replace(Notice n, Notice next) => window?.Replace(n, next);

    public static void Ask(string what, Action? action = null) => Show(new Notice("waiting", "Bloom AI", what, Tr("허용 또는 거절을 선택하세요", "Choose Allow or Deny"), ActionText: Tr("AI 채팅 열기", "Open AI Chat"), Action: action, State: WaitTone.Approval));

    /// Own the wait through both the Run Card attempt and any fallback to Bloom. No second generic wait card.
    public static void BeginApproval(string session, Notice n)
    {
        approving[session] = approving.GetValueOrDefault(session) + 1;
        Settled(session);
        if (n.Key is { } key) NoticeLog.Wait(key, n.LogHead, n.Title, n.Detail ?? n.Body, n.Click, "Claude Code", question: n.Questions is not null);
    }

    public static bool Approval(Notice n) => CardsAllowed && Show(n, asked: true);

    /// The approval was answered or given up: its card goes.
    public static void Approved(string session, string key)
    {
        if (approving.TryGetValue(session, out int open) && open > 1) approving[session] = open - 1;
        else approving.Remove(session);
        Settled(key);
    }

    /// Whether 조용한 시간 keeps a card away: all but one that waits for an answer (승인 대기) and 미리 보기's.
    internal static bool Hushed(Notice n, DateTime at) => n.Kind != "waiting" && !n.Sample && QuietHours.Now(at);

    /// A card (and its sound) — not over a full-screen game or presentation, unless asked for (미리 보기). `answers`: it
    /// says how something the user just did went, which 조용한 시간 lets through.
    private static bool Show(Notice n, bool sound = true, bool asked = false, bool answers = false)
    {
        if (!asked && !Quiet && UserBusy() || !answers && Hushed(n, DateTime.Now)) return false;
        if (window is null)
        {
            window = new NoticeWindow { Offscreen = Quiet };
            if (holding) window.Hold(true); // the place is being picked: the new card waits with the others
        }
        bool stayed = window.Add(n);
        if (stayed && sound && !Quiet) Chimes.Play(n.Kind);
        return stayed;
    }

    private static string Head(string who, string what) => $"{who}, {what}";

    /// "40초", "12분", "3시간 5분", "2일 4시간".
    public static string Span(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return Tr($"{Math.Max(1, (int)t.TotalSeconds)}초", $"{Math.Max(1, (int)t.TotalSeconds)}s");
        if (t.TotalHours < 1) return Tr($"{(int)t.TotalMinutes}분", $"{(int)t.TotalMinutes} min");
        if (t.TotalDays < 1) return t.Minutes > 0 ? Tr($"{(int)t.TotalHours}시간 {t.Minutes}분", $"{(int)t.TotalHours} hr {t.Minutes} min") : Tr($"{(int)t.TotalHours}시간", $"{(int)t.TotalHours} hr");
        return t.Hours > 0 ? Tr($"{(int)t.TotalDays}일 {t.Hours}시간", $"{(int)t.TotalDays}d {t.Hours}h") : Tr($"{(int)t.TotalDays}일", $"{(int)t.TotalDays}d");
    }
}
