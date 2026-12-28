using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's T3 part: under Bloom's chats a "T3 프로젝트" section (it folds; hidden while T3 isn't there) with a
/// line per project (it folds too; + starts a thread there) and its threads, five a project until 더 보기. A thread
/// carries a mark only while T3 works on it (a ring), it waits on the user (an orange dot) or it is pinned. One opened
/// reads as a chat (T3Chats follows it); its bar offers T3에서 열기, and its folder stands in the composer
/// (ChatWindow.Pickers).
internal sealed partial class ChatWindow
{
    private DispatcherTimer? findDelay;
    private bool t3Folded;
    private readonly HashSet<string> t3FoldedProjects = new();

    /// How faint a settled thread's line is.
    private const double SettledOpacity = 0.55;

    /// The size of the arrow before a project or a group, and of a pinned thread's pin.
    private const double FoldArrow = 10, PinSize = 14;

    private T3Chats T3 => host.Chats.T3;

    /// Typed in the filter: Bloom's list narrows at once, and T3 is asked (titleContains) a moment later.
    private void FindOnT3()
    {
        findDelay ??= NewDelay();
        findDelay.Stop();
        findDelay.Start();
    }

    private DispatcherTimer NewDelay()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(350) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (T3.Present) _ = T3.Refresh(query: find.Text.Trim());
        };
        return t;
    }

    private IEnumerable<T3Row> T3Matches()
    {
        var q = new Query(find.Text);
        return T3.Rows.Where(r => q.IsEmpty || Matcher.Score(q, new MatchTarget(r.Title)) > 0);
    }

    /// A new T3 thread in a project (null: the one last used).
    private void NewT3(string? project)
    {
        var t = T3.Draft();
        if (project is not null) T3.Pick(t, project == T3Chats.ScratchKey ? null : project);
        Open(t);
    }

    /// The section under Bloom's chats: by project, five threads each until 더 보기, then 더 불러오기 when T3 has more.
    private void BuildT3List()
    {
        bool filtering = find.Text.Trim().Length > 0;
        var groups = T3Chats.Groups(T3Matches(), T3.Projects);
        if (filtering && groups.Count == 0 && T3.ListState == "") return; // nothing of T3's matches: no section at all
        bool folded = t3Folded && !filtering;
        list.Children.Add(SideHead.Make(Tr("T3 프로젝트", "T3 Projects"), SmallButton(G.Add, Tr("새 T3 스레드 (Ctrl+Shift+N)", "New T3 thread (Ctrl+Shift+N)"), _ => NewT3(null)), first: false, folded, () =>
        {
            if (filtering) return;
            t3Folded = !t3Folded;
            BuildList();
        }));
        if (folded) return;
        foreach (var (projectId, name, rows) in groups)
        {
            string key = projectId ?? T3Chats.ScratchKey;
            bool open = filtering || !t3FoldedProjects.Contains(key);
            list.Children.Add(ProjectHeader(key, name, rows.Count, open, filtering));
            if (!open) continue;
            bool all = filtering || T3.Unfolded.Contains(key) || rows.FindIndex(r => r.Id == thread.T3?.ThreadId) >= T3Chats.PerProject;
            foreach (var row in all ? rows : rows.Take(T3Chats.PerProject)) list.Children.Add(T3Item(row));
            if (!all && rows.Count > T3Chats.PerProject)
                list.Children.Add(MoreLink(Tr($"{rows.Count - T3Chats.PerProject}개 더 보기", $"Show {rows.Count - T3Chats.PerProject} more"), ThreadKey(rows[T3Chats.PerProject]), () =>
                {
                    T3.Unfolded.Add(key);
                    BuildList();
                }));
        }
        if (T3.MoreCursor is not null && T3.ListState == "")
            list.Children.Add(MoreLink(Tr("스레드 더 불러오기", "Load more threads"), nameof(T3.MoreCursor), () => _ = T3.Refresh(more: true)));
        string? note = T3.ListState switch
        {
            "loading" => Tr("T3의 스레드를 읽는 중…", "Loading T3 threads…"),
            "t3-off" => Tr("T3에 연결하지 못했습니다. T3 Code가 켜져 있는지 확인하세요.", "Could not connect to T3. Make sure T3 Code is running."),
            "failed" => Tr("T3 스레드를 읽지 못했습니다.", "Could not load threads from T3."),
            _ when groups.Count == 0 => Tr("T3에 스레드가 없습니다. +를 눌러 새로 만드세요.", "No threads in T3. Use + to start one."),
            _ => null,
        };
        if (note is not null) list.Children.Add(Note(note));
        if (T3.ListState is "failed" or "t3-off")
        {
            var retry = ActionButton.Make(Tr("다시 연결", "Reconnect"), false, () => _ = RetryT3(fromSide: true));
            retry.Margin = new Thickness(SideSpace.Side, 4, SideSpace.Side, 0);
            retry.HorizontalAlignment = HorizontalAlignment.Left;
            ((InvokeBorder)retry).TakeKeyboard();
            list.Children.Add(retry);
        }
    }

    /// A project's line: an arrow (a click folds it), its name, how many threads are listed; + under the pointer.
    private SideRow ProjectHeader(string key, string name, int count, bool open, bool filtering)
    {
        var row = new SideRow(FoldMark(open), SideRow.Title(name, Theme.P.TextDim), SideRow.End(count.ToString()))
        {
            ToolTip = name,
            Actions = () => [SmallButton(G.Add, Tr("이 프로젝트에 새 스레드", "New thread in this project"), _ => NewT3(key))],
        };
        void Fold()
        {
            if (filtering) return;
            if (!t3FoldedProjects.Remove(key)) t3FoldedProjects.Add(key);
            BuildList();
        }
        if (!filtering) row.TakeKeyboard(Fold, ("project", key), () => !t3FoldedProjects.Contains(key));
        row.MouseLeftButtonUp += (_, e) =>
        {
            Fold();
            e.Handled = true;
        };
        return row;
    }

    /// Before a project or a group: the arrow it folds by.
    private static TextBlock FoldMark(bool open) => Theme.Glyph(open ? G.Down : G.Right, FoldArrow, Theme.P.TextDim);

    /// 더 보기 and 더 불러오기: faint words under the rows they add to.
    /// Several projects can have the same count. The first hidden row takes the link's focus when it opens.
    private static SideRow MoreLink(string text, object focusKey, Action click)
    {
        var row = new SideRow(null, SideRow.End(text));
        row.TakeKeyboard(click, focusKey);
        row.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return row;
    }

    private static (string, string) ThreadKey(T3Row row) => ("thread", row.Id);

    /// One T3 thread: its mark, its title, and when it last changed (답변 대기 or 작업 중 while it is not idle); a settled
    /// one (marked done in T3) faint.
    private SideRow T3Item(T3Row row)
    {
        bool on = thread.T3?.ThreadId == row.Id, settled = row.Settled && !on;
        string name = T3Name(row), when = Engine.Ago(row.Updated.ToLocalTime());
        // T3's own name of a model ("gpt-6") says whose it is only as an id of Bloom's
        string? id = row.Instance.Length > 0 && row.Model.Length > 0 ? AiModels.T3(row.Instance, row.Model) : null;
        string model = id is null ? "T3" : ShortWho(id);
        string? kind = AiMark.KindOf(id);
        FrameworkElement? lead = row.Waits ? WaitDot() : row.Active ? Ring() : row.Pinned ? Theme.Glyph(G.Pin, PinSize, Theme.P.TextDim) : null;
        FrameworkElement title = t3Renaming == row.Id ? T3RenameBox(row, name) : SideRow.Title(name, null);
        FrameworkElement end = SideRow.End(row.Waits ? TaskTone.Reply : row.Active ? TaskTone.Running : when, row.Waits ? TaskTone.WaitingInk : row.Active ? TaskTone.RunningInk : null);
        FrameworkElement? endMark = null;
        if (endMark is not null) end = SideRow.End(endMark, (TextBlock)end);
        var item = new SideRow(lead, title, end)
        {
            Opacity = settled ? SettledOpacity : 1,
            ToolTip = name + "\n" + model + ", " + when + (row.Pinned ? "\n" + Tr("고정됨", "Pinned") : "") + (row.Settled ? "\n" + Tr("T3에서 끝난 스레드", "Settled thread in T3") : ""),
            Chosen = on,
        };
        if (on) openRow = item;
        if (t3Renaming != row.Id) item.TakeKeyboard(() => Open(T3.Chat(row)), ThreadKey(row));
        if (t3Renaming != row.Id) item.Actions = () => [SmallButton(More, Tr("스레드 메뉴", "Thread menu"), b => menu.Open(T3Actions(row), b))];
        item.MouseLeftButtonUp += (_, e) =>
        {
            if (t3Renaming == row.Id) return;
            Open(T3.Chat(row));
            e.Handled = true;
        };
        item.MouseRightButtonUp += (_, e) =>
        {
            menu.Open(T3Actions(row));
            e.Handled = true;
        };
        return item;
    }

    private static string T3Name(T3Row row) => row.Title.Length > 0 ? row.Title : Tr("제목 없는 스레드", "Untitled thread");

    // ── a T3 chat's head ───────────────────────────────────────────────────────────────────────

    private void T3Header()
    {
        var r = thread.T3!;
        if (T3Chats.IsDraft(thread) && thread.Model == AiModels.T3Unset && T3.Models().FirstOrDefault() is { } first)
            thread.Model = first;
        var (_, name) = T3Title(thread);
        shownTitle = T3TitleKey(thread);
        title.Text = name;
        where.Text = "";
        where.ToolTip = null;
        tools.Children.Clear();
        if (r.ThreadId is not null)
        {
            if (!ApprovalShows(thread)) tools.Children.Add(OpenT3Button(r.ThreadId));
            if (T3.Rows.Find(x => x.Id == r.ThreadId) is { } row)
                tools.Children.Add(HeadKey.More(Tr("스레드 메뉴", "Thread menu"), b => menu.Open(T3Actions(row), b)));
        }
    }

    /// A T3 chat's project (폴더 없이 for a new scratch one) and its name.
    private (string Project, string Name) T3Title(ChatThread t)
    {
        var r = t.T3!;
        string project = FolderMenu.NameOf(T3, t);
        return (project, r.ThreadId is null && t.Messages.Count == 0 ? Tr("새 T3 스레드", "New T3 Thread") : t.Title);
    }

    /// What the head of a T3 chat shows, to tell when it is to be drawn again.
    private string T3TitleKey(ChatThread t)
    {
        var (project, name) = T3Title(t);
        return project + "\n" + name + "\n" + t.Model + "\n" + t.T3!.ThreadId + "\n" + Waiting(t) + "\n" + ApprovalShows(t);
    }

    /// The T3 provider instance a model runs on, for its tooltip ("claudeAgent", an account's name).
    private static string? T3Instance(string model) => AiModels.T3Parts(model) is { } p ? Tr($"T3 계정, {p.Instance}", $"T3 account, {p.Instance}") : null;

    // ── the composer of a T3 chat ──────────────────────────────────────────────────────────────

    /// The send key is 정지 (a click stops the turn): T3 works on the thread, no question waits and nothing is typed
    /// (typed words go into the turn). Never on an Antigravity thread (view-only).
    private bool T3Stops => thread.T3 is { ThreadId: not null, ViewOnly: false } && thread.Busy && thread.Messages[^1].Question is null && input.Text.Trim().Length == 0;

    /// Whether the window is on screen, in front or not.
    private bool Seen => IsVisible && WindowState != WindowState.Minimized;

    /// The window's place in front tells T3Chats how often to read the open T3 thread.
    private void WatchT3() => T3.Watch(thread.T3 is not null ? thread : null, Seen, IsActive);

    /// It comes on screen or leaves it: the new page's cards ask for their last words only while they are seen.
    private void OnSeen()
    {
        WatchT3();
        if (Seen) PaintNewPage();
    }

    private void OnT3List()
    {
        if (Dispatcher.HasShutdownStarted) return;
        BuildList();
        if (!IsT3Chat) return;
        if (T3Chats.IsDraft(thread))
        {
            T3.SyncDraft(thread);
            if (input.Text.Length > 0 || files.Count > 0) T3.HoldProject(thread);
        }
        if (T3Chats.IsDraft(thread) || shownTitle != (thread.T3 is null ? BloomTitleKey(thread) : T3TitleKey(thread))) Header();
    }

    private void OnT3Note(ChatThread t, string note)
    {
        if (ReferenceEquals(t, thread)) ShowToast(note);
    }

    private void OnTurns() => Dispatcher.BeginInvoke(() => T3.Wake());
}
