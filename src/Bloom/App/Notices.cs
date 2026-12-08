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

/// One card: its kind (start | done | waiting | limit | recover), the small line over it ("Claude Code · 작업 완료"),
/// what it is about, a line under that, and a key for a card that stays until its state ends (승인 대기). Action is the
/// button under the card; Click is what a click on the card itself does before it closes (a turn's card: go to its
/// session window). Gone runs when the card leaves for any reason; Buttons are a row of choices (an approval's 허용 · 거절);
/// Body is text shown whole, wrapped (what an approval would allow); Sample marks a made-up card of 미리 보기. Questions
/// are shown in place of Body, to answer on the card (AskUserQuestion), with Buttons after their 답하기. Badge is a small
/// tag after the head ("T3": a T3 Code session's card). Reply opens a row to type in when the card is pointed at (a T3
/// session's 진행 중: words into its turn), Buttons beside it; it answers with what came of the words.
internal sealed record Notice(string Kind, string Head, string Title, string? Detail, string? Key = null, string? ActionText = null, Action? Action = null, Action? Click = null,
    Action? Gone = null, IReadOnlyList<(string Text, Action Run)>? Buttons = null, string? Body = null, bool Sample = false, CardQuestions? Questions = null,
    string? Badge = null, Func<string, Task<(bool Ok, string Note)>>? Reply = null);

/// 알림: Claude Code and Codex turns (ClaudeWatch, CodexWatch — 진행 중, 작업 완료, 승인 대기) and the plan limits
/// (AiUsage — 한도 임박 · 소진, 한도 복구) as cards (NoticeWindow) with a sound each (Chimes). Every kind has its switch
/// in 설정 > 알림, and all of it stops with the main one. What is already true when watching starts (a turn already
/// running, a limit already low) is taken in silently, so a restart never repeats old news.
internal static class Notices
{
    public static Action? OpenUpdates { get; set; }
    public static Action? UpdateNow { get; set; } // Host.UpdateNow: saved, then the downloaded update goes in
    // 진행 중 waits a moment (quick turns stay quiet; a program's run — a tool checking something — longer), and
    // 작업 완료 needs a turn that took a while
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(4), HeadlessStartDelay = TimeSpan.FromSeconds(15), ShortestDone = TimeSpan.FromSeconds(10);
    private const double LowLeft = 20; // 한도 임박 at this much (%) left
    // a look every 2 s while a turn runs or one changed in the last 30 s, every 4 s when all is quiet (a new turn's 진행 중
    // waits StartDelay anyway, and the turn is then a running one)
    private static readonly TimeSpan Brisk = TimeSpan.FromSeconds(2), Calm = TimeSpan.FromSeconds(4), Settling = TimeSpan.FromSeconds(30);

    private static readonly ClaudeWatch claude = new();
    private static readonly CodexWatch codex = new();
    private static readonly Dictionary<string, DispatcherTimer> starting = new(); // 진행 중 waits a moment: quick turns stay quiet
    private static readonly Dictionary<string, (int level, DateTime? resets)> levels = new(); // account|limit → 0 fine, 1 low, 2 used up
    private static readonly Dictionary<string, int> approving = new(); // a session's key → its approval cards open now (ClaudeApprovals)
    private static Dictionary<string, AgentTask> last = new();
    private static DispatcherTimer? tick;
    private static NoticeWindow? window;
    private static bool first = true, polling, holding;
    private static DateTime lastChange; // a turn started, ended, or began or stopped waiting (UTC)
    private static volatile bool limitsDirty = true; // new usage numbers: the limits are compared on the next look
    private static DateTime nextReset = DateTime.MaxValue; // the soonest reset ahead: a passed one reads as 0 % from then

    /// QA measuring runs: cards stay off-screen and make no sound.
    public static bool Quiet;

    /// Host, once (not in QA runs): a look every 2 seconds while 알림 is on.
    public static void Start(Dispatcher ui)
    {
        claude.Finished += (t, took) => ui.BeginInvoke(() => Done(t, took));
        codex.Finished += (t, took) => ui.BeginInvoke(() => Done(t, took));
        AiUsage.Updated += () => limitsDirty = true;
        tick = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = Brisk };
        tick.Tick += async (_, _) => await Look();
        Apply();
    }

    /// The main switch changed (설정 > 알림): watching runs only while it is on; turned off, everything is forgotten.
    public static void Apply()
    {
        if (tick is null) return;
        tick.IsEnabled = Settings.Current.Notices;
        if (Settings.Current.Notices) return;
        foreach (var t in starting.Values) t.Stop();
        starting.Clear();
        levels.Clear();
        limitsDirty = true; // on again: what is true then is taken in silently
        last = new();
        first = true;
        window?.Clear();
        NoticeLog.SettleAll();
    }

    /// 미리 보기 (설정 > 알림, and after a position or size change): a made-up card of each kind switched on, in place of
    /// the made-up ones shown before; real cards on screen stay.
    public static void Preview(bool one = false)
    {
        var s = Settings.Current;
        var all = new (bool on, Notice n)[]
        {
            (s.NoticeStart, new Notice("start", Tr("Claude Code · 진행 중", "Claude Code · In Progress"), Tr("알림 미리 보기", "Notification Preview"), Tr("현재 작업 표시", "Shows current task"), Sample: true)),
            (s.NoticeDone, new Notice("done", Tr("Codex · 작업 완료", "Codex · Task Completed"), Tr("알림 미리 보기", "Notification Preview"), Tr("소요 시간 3분", "Duration: 3m"), Sample: true)),
            (s.NoticeWaiting, new Notice("waiting", Tr("Claude Code · 승인 대기", "Claude Code · Waiting for Approval"), Tr("알림 미리 보기", "Notification Preview"), Tr("승인 대기 · 클릭하여 세션으로 이동", "Waiting for approval · Click to go to session"), Click: () => { }, Sample: true)), // no session behind a preview: the click only closes it
            (s.NoticeLimit, new Notice("limit", Tr("Claude · 한도 임박", "Claude · Limit Almost Reached"), Tr("주간 한도 18% 남음", "18% of weekly limit remaining"), Tr("2일 뒤 초기화", "Resets in 2 days"), Sample: true)),
            (s.NoticeWindows, new Notice("windows", Tr("메일", "Mail"), Tr("알림 미리 보기", "Notification Preview"), Tr("다른 앱의 Windows 알림 · 클릭하면 알림 센터", "Windows notifications from other apps · Click to open Notification Center"), Click: () => { }, Sample: true)),
            (s.NoticeRecover, new Notice("recover", Tr("ChatGPT · 한도 복구", "ChatGPT · Limit Reset"), Tr("5시간 한도 초기화 완료", "5-hour limit has reset"), null, Sample: true)),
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

    /// A Claude Code turn while the Run Card add-on shows the turns itself (RunCardLink): its 진행 중 · 작업 완료 · 승인
    /// 대기 cards stay away (알림 센터 still keeps them). Codex's are not the add-on's.
    private static bool OnRunCard(string key) => RunCardLink.ShowsTurns && key.StartsWith("claude:", StringComparison.Ordinal);

    /// Windows says now is not the time: the PC is locked, or a full-screen app, game or presentation is in front.
    private static bool UserBusy() => Native.Win32.SHQueryUserNotificationState(out int state) == 0 && state is >= 1 and <= 4;

    private static async Task Look()
    {
        if (polling) return;
        polling = true;
        try
        {
            var now = await Task.Run(() =>
            {
                var list = claude.Poll();
                list.AddRange(codex.Poll());
                return list;
            });
            Compare(now);
            // the numbers change only with a look at the usage or when a reset time passes
            if (limitsDirty || DateTime.Now >= nextReset.AddMinutes(-1)) Limits();
            Pace();
        }
        catch (Exception e)
        {
            Log.Error("notices", e);
        }
        finally
        {
            polling = false;
        }
    }

    /// A turn of a session started or ended, or began or stopped waiting (the AI chat's T3 side reads its thread then:
    /// T3Chats.Wake). Raised where Notices polls (the UI thread).
    public static event Action? TurnsChanged;

    /// 진행 중 for a turn that is new (after a moment), 승인 대기 for one that started waiting; a wait card goes when it ends.
    private static void Compare(List<AgentTask> tasks)
    {
        if (!first && tasks.Count == 0 && last.Count == 0) return; // nothing ran and nothing runs: nothing to compare
        var now = tasks.ToDictionary(t => t.Key);
        bool changed = !first && (now.Count != last.Count || tasks.Any(t => !last.TryGetValue(t.Key, out var was) || was.Waiting != t.Waiting));
        if (changed) lastChange = DateTime.UtcNow;
        foreach (var t in tasks)
        {
            last.TryGetValue(t.Key, out var before);
            if (!first && before is null && !t.Waiting) Starting(t);
            if (t.Waiting && before?.Waiting != true)
            {
                Cancel(t.Key);
                if (!first && !approving.ContainsKey(t.Key)) _ = Waiting(t);
            }
            else if (!t.Waiting && before?.Waiting == true) Settled(t.Key);
        }
        foreach (var key in last.Keys.Where(k => !now.ContainsKey(k)))
        {
            Cancel(key);
            Settled(key);
        }
        last = now;
        first = false;
        if (changed) TurnsChanged?.Invoke();
    }

    /// The next look's distance: Brisk while a turn runs or settles, Calm otherwise.
    private static void Pace()
    {
        if (tick is null) return;
        var want = last.Count > 0 || DateTime.UtcNow - lastChange < Settling ? Brisk : Calm;
        if (tick.Interval != want) tick.Interval = want;
    }

    /// A wait (or the turn) ended: its card goes, and 알림 센터's waiting line with it.
    private static void Settled(string key)
    {
        window?.Remove(key);
        NoticeLog.Settle(key);
    }

    private static void Starting(AgentTask t)
    {
        if (!Settings.Current.NoticeStart || tick is null) return;
        var wait = new DispatcherTimer(DispatcherPriority.Background, tick.Dispatcher) { Interval = t.Headless ? HeadlessStartDelay : StartDelay };
        wait.Tick += async (_, _) =>
        {
            Cancel(t.Key);
            // done already, or asking; or the add-on took the turns meanwhile (one that started while it showed them gets
            // no late card when it goes)
            if (!Still(t.Key, out _)) return;
            string? t3 = await T3Session(t.Key);
            if (!Still(t.Key, out var now)) return; // it ended while T3 was looked up
            var n = new Notice("start", Head(now.Tool, Tr("진행 중", "In progress")), now.Title, now.Prompt is { } p ? $"“{p}”" : null, Click: Jump(now));
            Show(t3 is null ? n : n with { Badge = "T3", Reply = words => Said(t3, words), Buttons = T3Buttons(now, t3) });
        };
        starting[t.Key] = wait;
        wait.Start();
    }

    /// The turn `key` still runs and asks nothing, and no add-on shows it.
    private static bool Still(string key, out AgentTask now) => last.TryGetValue(key, out now!) && !now.Waiting && !OnRunCard(key);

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
            T3Agent.ViewOnly => T3Threads.ViewOnlyNote,
            T3Agent.Unchecked => T3Threads.UncheckedNote,
            _ => Tr("보내지 못했어요", "Failed to send"),
        };

    /// A session started waiting: a T3 session's question asked on its card (답하기 sends the answers to T3), else
    /// today's 승인 대기 card.
    private static async Task Waiting(AgentTask t)
    {
        try
        {
            await Ask(t);
        }
        catch (Exception e)
        {
            Log.Error("notice waiting", e);
        }
    }

    private static async Task Ask(AgentTask t)
    {
        var n = new Notice("waiting", Head(t.Tool, Tr("승인 대기", "Awaiting approval")), t.Title, Tr("승인 대기", "Awaiting approval"), t.Key, Click: Jump(t));
        if (await T3Session(t.Key) is { } session
            && await Task.Run(() => T3Agent.Question(session, CancellationToken.None)) is { Count: > 0 } asked)
            n = n with
            {
                Head = Head(t.Tool, Tr("질문", "Question")),
                Detail = null,
                Badge = "T3",
                Questions = new CardQuestions(asked, given => _ = AnswerT3(t, session, given)),
                Buttons = [(Tr("T3에서 열기", "Open in T3"), () => ToSession(session, null))],
            };
        // the wait ended, or an approval card took its place, while T3 was asked
        if (!last.TryGetValue(t.Key, out var now) || !now.Waiting || approving.ContainsKey(t.Key)) return;
        NoticeLog.Wait(t.Key, n.Head, n.Title, n.Detail, n.Click);
        if (Settings.Current.NoticeWaiting && !OnRunCard(t.Key)) Show(n);
    }

    /// The answers of a T3 question card to its thread: the card goes when they went; else a card says why, and the
    /// question shows again while it is still asked.
    private static async Task AnswerT3(AgentTask t, string session, IReadOnlyDictionary<string, string> given)
    {
        var sent = await Task.Run(() => T3Agent.Answer(session, given, CancellationToken.None));
        if (sent.Ok)
        {
            Settled(t.Key);
            return;
        }
        window?.Remove(t.Key);
        Result(false, Head(t.Tool, Tr("질문", "Question")), t.Title, SentNote(sent));
        if (sent.How != "no-question" && last.TryGetValue(t.Key, out var now) && now.Waiting) _ = Waiting(now);
    }

    private static void Cancel(string key)
    {
        if (starting.Remove(key, out var t)) t.Stop();
    }

    private static void Done(AgentTask t, TimeSpan took)
    {
        Cancel(t.Key);
        window?.Remove(t.Key);
        if (!Settings.Current.Notices || took < ShortestDone) return;
        Card(Settings.Current.NoticeDone && !OnRunCard(t.Key), new Notice("done", Head(t.Tool, Tr("작업 완료", "Completed")), t.Title, Tr($"소요 시간 {Span(took)}", $"Duration: {Span(took)}"), Click: Jump(t)), true);
    }

    /// A 디자인 실험실 run that ended while the AI chat window wasn't in front (ChatWindow): 작업 완료 or 실패 (with the
    /// run's own error) under 작업 완료's switch; a click opens the experiment.
    public static void LabEnded(bool ok, string title, string? error, TimeSpan took, Action open)
    {
        QaResults?.Add((ok ? "✓ " : "✕ ") + title);
        if (!Settings.Current.Notices) return;
        string detail = !ok && error is { Length: > 0 } e ? e : Tr($"소요 시간 {Span(took)}", $"Duration: {Span(took)}");
        Card(Settings.Current.NoticeDone, new Notice(ok ? "done" : "limit", Head(Tr("디자인 실험실", "Design Lab"), ok ? Tr("작업 완료", "Completed") : Tr("실패", "Failed")), title, detail, Click: open), ok);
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
                        Card(s.NoticeRecover, new Notice("recover", Head(who, Tr("한도 복구", "Limit reset")), Tr($"{l.Title} 한도 초기화 완료", $"{l.Title} limit has reset"), null), true);
                    continue;
                }
                if (level < before.level) continue;
                Card(s.NoticeLimit, level == 2
                    ? new Notice("limit", Head(who, Tr("한도 소진", "Limit Reached")), Tr($"{l.Title} 한도 소진", $"{l.Title} limit reached"), ResetsIn(l))
                    : new Notice("limit", Head(who, Tr("한도 임박", "Limit almost reached")), Tr($"{l.Title} 한도 {Math.Round(left)}% 남음", $"{Math.Round(left)}% of {l.Title} limit remaining"), ResetsIn(l)), false);
            }
        nextReset = soonest;
    }

    /// A card of a kind with its own switch in 설정 > 알림 (`on`); 알림 센터 keeps it either way (`ok`: how it reads there).
    private static void Card(bool on, Notice n, bool ok)
    {
        NoticeLog.Add(ok, n.Head, n.Title, n.Detail, null, open: n.Click);
        if (on) Show(n);
    }

    /// "40분 뒤 초기화" for a limit whose reset is ahead.
    private static string? ResetsIn(UsageLimit l) => l.Resets is { } at && at > DateTime.Now ? Tr($"{Span(at - DateTime.Now)} 뒤 초기화", $"Resets in {Span(at - DateTime.Now)}") : null;

    /// The account as the cards name it: "Claude Ultra", and whose when one kind has several.
    private static string Who(UsageAccount a, List<UsageAccount> all) => (a.Plan is { Length: > 0 } plan ? $"{a.Name} {plan}" : a.Name) + (AiUsage.Who(a, all) is { } whose ? $" · {whose}" : "");

    /// The end of something the user started in Bloom (a hidden 내 명령 script, a chain with skipped lines, a file moved
    /// or copied): shown whether or not 작업 알림 is on, as it answers the user's own action.
    /// `click`: what a click on the card itself does (an AI command's result: its chat). `keep`: 알림 센터 keeps it too
    /// (내 명령's results, with the chat `thread` an AI command's answer went into).
    public static void Result(bool ok, string head, string title, string? detail, string? actionText = null, Action? action = null, Action? click = null, bool keep = false, string? thread = null)
    {
        QaResults?.Add((ok ? "✓ " : "✕ ") + title + (detail is null ? "" : " · " + detail));
        if (keep) NoticeLog.Add(ok, head, title, detail, thread, open: thread is null ? action : null);
        Show(new Notice(ok ? "done" : "limit", head, title, detail, ActionText: actionText, Action: action, Click: click));
    }

    /// QA runs (`--qa-set datawipe`): the result cards' lines, in order.
    internal static List<string>? QaResults;

    /// QA runs: the cards shown now, as a picture.
    internal static void CaptureForQa(string file) => window?.Capture(file);

    /// A new Bloom is downloaded (Updates): it goes in at the next start, or now with 다시 시작해서 업데이트 (the same as
    /// 설정 > 정보's); a card without a sound.
    public static void UpdateReady(string version)
    {
        var choices = new List<(string Text, Action Run)>();
        if (UpdateNow is { } now) choices.Add((Tr("다시 시작해서 업데이트", "Restart to update"), now));
        if (OpenUpdates is { } open) choices.Add((Tr("업데이트 설정", "Update Settings"), open));
        Show(new Notice("done", Tr("Bloom · 업데이트", "Bloom · Update"), Tr($"새 버전 {version} 다운로드 완료", $"New version {version} downloaded"),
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
        QaResults?.Add("✓ " + title + (detail is null ? "" : " · " + detail));
        return Show(new Notice("done", head, title, detail, Buttons: buttons));
    }

    public static void Ask(string what, Action? action = null) => Show(new Notice("waiting", Tr("Bloom AI · 승인 대기", "Bloom AI · Waiting for Approval"), what, Tr("허용 또는 거절을 선택하세요", "Choose Allow or Deny"), ActionText: Tr("AI 채팅 열기", "Open AI Chat"), Action: action));

    /// Claude Code asks through Bloom's hook (ClaudeApprovals): its card, in place of the session's 승인 대기 card. False
    /// when no card can show now (알림 off, a full-screen app in front): the terminal asks.
    public static bool Approval(string session, Notice n)
    {
        if (!CardsAllowed) return false;
        approving[session] = approving.GetValueOrDefault(session) + 1;
        Settled(session); // this card takes the session's 승인 대기 place
        if (n.Key is { } key) NoticeLog.Wait(key, n.Head, n.Title, n.Detail ?? n.Body, n.Click);
        Show(n, asked: true);
        return true;
    }

    /// The approval was answered or given up: its card goes.
    public static void Approved(string session, string key)
    {
        if (approving.TryGetValue(session, out int open) && open > 1) approving[session] = open - 1;
        else approving.Remove(session);
        Settled(key);
    }

    /// A card (and its sound) — not over a full-screen game or presentation, unless asked for (미리 보기).
    private static bool Show(Notice n, bool sound = true, bool asked = false)
    {
        if (!asked && !Quiet && UserBusy()) return false;
        if (window is null)
        {
            window = new NoticeWindow { Offscreen = Quiet };
            if (holding) window.Hold(true); // the place is being picked: the new card waits with the others
        }
        bool stayed = window.Add(n);
        if (stayed && sound && !Quiet) Chimes.Play(n.Kind);
        return stayed;
    }

    private static string Head(string who, string what) => $"{who} · {what}";

    /// "40초", "12분", "3시간 5분", "2일 4시간".
    public static string Span(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return Tr($"{Math.Max(1, (int)t.TotalSeconds)}초", $"{Math.Max(1, (int)t.TotalSeconds)}s");
        if (t.TotalHours < 1) return Tr($"{(int)t.TotalMinutes}분", $"{(int)t.TotalMinutes} min");
        if (t.TotalDays < 1) return t.Minutes > 0 ? Tr($"{(int)t.TotalHours}시간 {t.Minutes}분", $"{(int)t.TotalHours} hr {t.Minutes} min") : Tr($"{(int)t.TotalHours}시간", $"{(int)t.TotalHours} hr");
        return t.Hours > 0 ? Tr($"{(int)t.TotalDays}일 {t.Hours}시간", $"{(int)t.TotalDays}d {t.Hours}h") : Tr($"{(int)t.TotalDays}일", $"{(int)t.TotalDays}d");
    }
}
