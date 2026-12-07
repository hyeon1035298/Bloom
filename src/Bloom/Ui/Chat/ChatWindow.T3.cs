using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's T3 part: under Bloom's chats a "T3 프로젝트" section (it folds; hidden while T3 isn't there) with
/// a line per project (it folds too; + starts a thread there) and its threads, five a project until 더 보기. A thread's
/// dot shows only while T3 works on it (a ring) or waits on the user (orange). One opened reads as a chat (T3Chats
/// follows it); its bar names its project and offers T3에서 열기; a new one's empty page offers T3's projects as cards.
internal sealed partial class ChatWindow
{
    private DispatcherTimer? findDelay;
    private bool t3Folded;
    private readonly HashSet<string> t3FoldedProjects = new();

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
        list.Children.Add(T3Label(filtering));
        if (t3Folded && !filtering) return;
        foreach (var (projectId, name, rows) in groups)
        {
            string key = projectId ?? T3Chats.ScratchKey;
            bool open = filtering || !t3FoldedProjects.Contains(key);
            list.Children.Add(ProjectHeader(key, name, rows.Count, open, filtering));
            if (!open) continue;
            bool all = filtering || T3.Unfolded.Contains(key);
            foreach (var row in all ? rows : rows.Take(T3Chats.PerProject)) list.Children.Add(T3Item(row));
            if (!all && rows.Count > T3Chats.PerProject)
                list.Children.Add(MoreLink(Tr($"{rows.Count - T3Chats.PerProject}개 더 보기", $"Show {rows.Count - T3Chats.PerProject} more"), () =>
                {
                    T3.Unfolded.Add(key);
                    BuildList();
                }));
        }
        if (T3.MoreCursor is not null && T3.ListState == "")
            list.Children.Add(MoreLink(Tr("스레드 더 불러오기", "Load more threads"), () => _ = T3.Refresh(more: true)));
        string? note = T3.ListState switch
        {
            "loading" => Tr("T3의 스레드를 읽는 중…", "Loading T3 threads…"),
            "t3-off" => Tr("T3에 닿지 못했어요. T3 Code가 켜져 있는지 보세요.", "Could not connect to T3. Make sure T3 Code is running."),
            "failed" => Tr("T3의 스레드를 읽지 못했어요.", "Could not load threads from T3."),
            _ when groups.Count == 0 => Tr("T3에 스레드가 없어요. +를 눌러 새로 만드세요.", "No threads in T3. Use + to start one."),
            _ => null,
        };
        if (note is not null)
        {
            var none = Theme.T(Hangul.KeepAll(note), 12, Theme.P.TextFaint, null, false);
            none.TextWrapping = TextWrapping.Wrap;
            none.Margin = new Thickness(18, 6, 18, 4);
            list.Children.Add(none);
        }
    }

    /// "T3 프로젝트" over the projects: a click folds the section, + starts a thread (Ctrl+Shift+N).
    private SmoothBorder T3Label(bool filtering)
    {
        bool open = !t3Folded || filtering;
        var g = new Grid { Height = 30 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Theme.T(Tr("T3 프로젝트", "T3 Projects"), 11, Theme.P.TextFaint, Theme.Regular, false);
        t.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(t);
        var chevron = Theme.Glyph(open ? '' : '', 8, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.Margin = new Thickness(6, 1, 0, 0);
        Grid.SetColumn(chevron, 1);
        g.Children.Add(chevron);
        var add = SmallButton(G.Add, Tr("새 T3 스레드 (Ctrl+Shift+N)", "New T3 thread (Ctrl+Shift+N)"), _ => NewT3(null));
        add.Width = add.Height = 24;
        Grid.SetColumn(add, 2);
        g.Children.Add(add);
        var label = new SmoothBorder { Child = g, Margin = new Thickness(16, 10, 12, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        label.MouseLeftButtonUp += (_, e) =>
        {
            if (filtering) return;
            t3Folded = !t3Folded;
            BuildList();
            e.Handled = true;
        };
        return label;
    }

    /// A project's line: a chevron (a click folds it), its name, how many threads are listed; + under the pointer.
    private SmoothBorder ProjectHeader(string key, string name, int count, bool open, bool filtering)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var chevron = Theme.Glyph(open ? '' : '', 9, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(chevron);
        var n = Theme.T(name, 13, Theme.P.TextDim, Theme.Regular);
        n.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(n, 1);
        g.Children.Add(n);
        var c = Theme.T(count.ToString(), 11, Theme.P.TextFaint, Theme.Regular, false);
        c.VerticalAlignment = VerticalAlignment.Center;
        c.Margin = new Thickness(8, 0, 4, 0);
        Grid.SetColumn(c, 2);
        g.Children.Add(c);
        var add = SmallButton(G.Add, Tr("이 프로젝트에 새 스레드", "New thread in this project"), _ => NewT3(key));
        add.Visibility = Visibility.Collapsed;
        Grid.SetColumn(add, 3);
        g.Children.Add(add);
        var header = new SmoothBorder
        {
            Height = 30,
            CornerRadius = Radii.Row(8),
            Margin = new Thickness(8, 0, 8, 0),
            Padding = new Thickness(8, 0, 4, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = g,
            ToolTip = name,
        };
        header.MouseEnter += (_, _) =>
        {
            header.Background = Theme.P.Hover;
            add.Visibility = Visibility.Visible;
        };
        header.MouseLeave += (_, _) =>
        {
            header.Background = Brushes.Transparent;
            add.Visibility = Visibility.Collapsed;
        };
        header.MouseLeftButtonUp += (_, e) =>
        {
            if (filtering) return;
            if (!t3FoldedProjects.Remove(key)) t3FoldedProjects.Add(key);
            BuildList();
            e.Handled = true;
        };
        return header;
    }

    /// 더 보기 and 더 불러오기: quiet words under a project, lit only under the pointer.
    private static SmoothBorder MoreLink(string text, Action click)
    {
        var t = Theme.T(text, 12, Theme.P.TextFaint, Theme.Regular, false);
        var b = new SmoothBorder { Child = t, Height = 28, CornerRadius = Radii.Row(8), Padding = new Thickness(36, 0, 10, 0), Margin = new Thickness(8, 0, 8, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        t.VerticalAlignment = VerticalAlignment.Center;
        b.MouseEnter += (_, _) =>
        {
            b.Background = Theme.P.Hover;
            t.Foreground = Theme.P.TextDim;
        };
        b.MouseLeave += (_, _) =>
        {
            b.Background = Brushes.Transparent;
            t.Foreground = Theme.P.TextFaint;
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// One T3 thread on one line: a dot only while T3 works on it or waits on the user, its title, then its model and
    /// when it last changed (답 대기 / 일하는 중 while it is not idle); a settled one (marked done in T3) faint: the
    /// whole line faded, or in 이슬 its title in the faint ink (faded over the glass, its words fell under 4.5:1).
    private SmoothBorder T3Item(T3Row row)
    {
        bool on = thread.T3?.ThreadId == row.Id;
        bool settled = row.Settled && !on, dew = UiStyle.Dew;
        bool asking = row.Pending > 0 || row.Status == "waiting";
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (StateDot(row) is { } dot) g.Children.Add(dot);
        else if (row.Pinned)
        {
            var pin = Theme.Glyph(G.Pin, 10, Theme.P.TextFaint);
            pin.VerticalAlignment = VerticalAlignment.Center;
            pin.ToolTip = Tr("고정됨", "Pinned");
            g.Children.Add(pin);
        }
        string name = row.Title.Length > 0 ? row.Title : Tr("제목 없는 스레드", "Untitled thread");
        FrameworkElement title = t3Renaming == row.Id ? T3RenameBox(row, name) : Theme.T(name, 13, settled && dew ? Theme.P.TextFaint : Theme.P.Text, on ? Theme.Semi : Theme.Regular);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        g.Children.Add(title);
        string model = row.Instance.Length > 0 && row.Model.Length > 0 ? ShortWho(AiModels.T3(row.Instance, row.Model)) : "T3";
        string sub = asking ? Tr("답변 대기", "Needs reply") : row.Active ? Tr("일하는 중", "Working") : model + " · " + Engine.Ago(row.Updated.ToLocalTime());
        var meta = Theme.T(sub, 11, asking ? Theme.P.Warn : Theme.P.TextFaint, Theme.Regular, false);
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Margin = new Thickness(8, 1, 0, 0);
        Grid.SetColumn(meta, 2);
        g.Children.Add(meta);
        var more = SmallButton(More, Tr("스레드 메뉴", "Thread menu"), b => menu.Open(T3Actions(row), b));
        more.Visibility = Visibility.Collapsed;
        more.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(more, 3);
        g.Children.Add(more);
        var item = new SmoothBorder
        {
            Height = 32,
            CornerRadius = Radii.Row(8),
            Margin = new Thickness(8, 0, 8, 0),
            Padding = new Thickness(26, 0, 6, 0),
            Background = on ? Theme.P.Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = g,
            Opacity = settled && !dew ? 0.55 : 1,
            ToolTip = row.Settled ? name + "\n" + Tr("T3에서 끝난 스레드", "Settled thread in T3") : name,
        };
        item.MouseEnter += (_, _) =>
        {
            if (!on) item.Background = Theme.P.Hover;
            if (t3Renaming == row.Id) return;
            more.Visibility = Visibility.Visible;
            meta.Visibility = Visibility.Collapsed;
        };
        item.MouseLeave += (_, _) =>
        {
            if (!on) item.Background = Brushes.Transparent;
            more.Visibility = Visibility.Collapsed;
            meta.Visibility = Visibility.Visible;
        };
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

    /// A rose ring while T3 works on the thread, orange while it waits on the user; none while it rests.
    private static Ellipse? StateDot(T3Row row)
    {
        bool asking = row.Pending > 0 || row.Status == "waiting";
        if (!asking && !row.Active) return null;
        var dot = new Ellipse { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        if (asking)
        {
            dot.Fill = Theme.P.Warn;
            dot.ToolTip = Tr("답을 기다리는 중", "Waiting for reply");
        }
        else
        {
            dot.Stroke = Theme.P.Accent;
            dot.StrokeThickness = 1.6;
            dot.ToolTip = Tr("일하는 중", "Working");
        }
        return dot;
    }

    // ── a T3 chat's bar and chips ──────────────────────────────────────────────────────────────

    /// The bar of a T3 chat: its name, its project faint after it, a T3 tag; T3에서 열기 once the thread is there.
    private void T3Header()
    {
        var r = thread.T3!;
        if (r.ThreadId is null && thread.Messages.Count == 0)
        {
            // a new chat shows a model it can start on; nothing is saved until one is picked
            var ids = NewT3Models();
            if (ids.Count > 0 && !ids.Contains(thread.Model)) thread.Model = ids[0];
        }
        var (project, name) = T3Title(thread);
        shownTitle = T3TitleKey(thread);
        title.Text = name;
        where.Text = project;
        titleBadge.Content = Badge();
        tools.Children.Clear();
        if (r.ThreadId is not null)
        {
            tools.Children.Add(GhostButton(G.NewWindow, Tr("T3에서 열기", "Open in T3"), () =>
            {
                if (!T3Chats.OpenInT3(thread)) ShowToast(Tr("T3를 열지 못했어요", "Could not open T3"));
            }));
            if (T3.Rows.Find(x => x.Id == r.ThreadId) is { } row)
                tools.Children.Add(SmallButton(More, Tr("스레드 메뉴", "Thread menu"), b => menu.Open(T3Actions(row), b)));
        }
    }

    /// The models a new T3 thread can start on (T3Chats.Models), with the chat's own first when T3 lists it nowhere.
    private List<string> NewT3Models()
    {
        var ids = T3.Models();
        if (AiModels.T3Parts(thread.Model) is not null && !ids.Contains(thread.Model) && !T3Threads.AntigravityModel(thread.Model)) ids.Insert(0, thread.Model);
        return ids;
    }

    /// A T3 thread's chips: its model and its reasoning level (both lists: a new thread starts on them, an open one takes
    /// them from its next turn, T3Chats.Configure), then its permission mode as T3 holds it (shown only).
    private void T3Chips()
    {
        var r = thread.T3!;
        bool fresh = r.ThreadId is null && thread.Messages.Count == 0, can = !r.ViewOnly;
        if (fresh && NewT3Models().Count == 0)
            chips.Children.Add(Chip(Tr("모델 없음", "No model"), null, "model", null, null));
        else
            chips.Children.Add(Chip(AiModels.Name(thread.Model), ProviderLogo(thread.Model), "model", can ? OpenT3Models : null, can ? Tr("모델 (Ctrl+M)", "Model (Ctrl+M)") : T3Instance(thread.Model)));
        if (can && T3.EffortsFor(thread.Model, thread) is { Current: { } level })
        {
            chips.Children.Add(ChipRule());
            chips.Children.Add(Chip(T3EffortName(level), null, "effort", OpenT3Efforts, Tr("생각 수준 (Ctrl+E)", "Thinking effort (Ctrl+E)")));
        }
        chips.Children.Add(ChipRule());
        var mode = Chip(Tr("전체 접근", "Full access"), null, "mode", null, Tr("T3 권한 모드 · T3에서 바꿉니다", "T3 permission mode · Change it in T3"));
        if (mode.Child is StackPanel sp)
        {
            var lockGlyph = Theme.Glyph(G.Lock, 11, Theme.P.TextFaint);
            lockGlyph.VerticalAlignment = VerticalAlignment.Center;
            lockGlyph.Margin = new Thickness(0, 1, 6, 0);
            sp.Children.Insert(0, lockGlyph);
            if (sp.Children[^1] is TextBlock words) words.Foreground = Theme.P.TextDim;
        }
        chips.Children.Add(mode);
    }

    /// A T3 level by Bloom's name for it where Bloom has one (낮음, 높음…), else T3's own word.
    private static string T3EffortName(string level) => AiModels.ClaudeEfforts.Contains(level) ? AiModels.EffortName(level) : level;

    /// The model list of a T3 chat (Ctrl+M): what T3 can run (its catalog, read the first time), the chat's own first.
    private async void OpenT3Models(FrameworkElement chip)
    {
        var t = thread;
        if (T3.Catalog is null) await T3.Capabilities();
        if (!ReferenceEquals(t, thread) || !chip.IsLoaded) return;
        var items = NewT3Models().Select(m => new PickerItem(AiModels.Name(m), T3Instance(m), Checked: m == t.Model, Run: () => _ = ConfigureT3(t, m, null))).ToList();
        if (items.Count > 0) picker.Open(items, chip, above: true);
    }

    /// The model list of a Bloom chat T3 runs (설정 > AI 'AI 채팅에 T3 사용'): T3's models as a new T3 thread's, the chat's
    /// own first; the pick goes with its next turn (T3Session sets the thread to it).
    private async void OpenBloomT3Models(FrameworkElement chip)
    {
        var t = thread;
        if (T3.Catalog is null) await T3.Capabilities();
        if (!ReferenceEquals(t, thread) || !chip.IsLoaded) return;
        var items = NewT3Models().Select(m => new PickerItem(AiModels.Name(m), T3Instance(m), Checked: m == t.Model, Run: () =>
        {
            Chats.SetModel(t, m);
            Header();
        })).ToList();
        if (items.Count > 0) picker.Open(items, chip, above: true);
    }

    private void OpenT3Efforts(FrameworkElement chip)
    {
        var t = thread;
        if (T3.EffortsFor(t.Model, t) is not { } effort) return;
        var items = effort.Values.Select(v => new PickerItem(T3EffortName(v), Checked: v == effort.Current, Run: () => _ = ConfigureT3(t, t.Model, v))).ToList();
        picker.Open(items, chip, above: true);
    }

    /// A model or level picked for a T3 chat: a new one starts on it; an open thread takes it (from its next turn when it
    /// is working), or a note says why not.
    private async System.Threading.Tasks.Task ConfigureT3(ChatThread t, string model, string? effort)
    {
        var (sent, nextTurn) = await T3.Configure(t, model, effort);
        if (!sent.Ok) ShowToast(T3Chats.ManageNote(sent));
        else if (t.T3?.ThreadId is not null) ShowToast(nextTurn ? Tr("다음 답변부터 적용됩니다", "Applies from the next turn") : Tr("바꿨습니다", "Changed"));
        if (ReferenceEquals(t, thread)) Header();
    }

    /// A T3 chat's bar: its project (폴더 없이 for a new scratch one) and its name.
    private (string Project, string Name) T3Title(ChatThread t)
    {
        var r = t.T3!;
        string project = r.ThreadId is null && r.Scratch ? Tr("폴더 없이", "No folder") : T3.Projects.FirstOrDefault(p => p.Id == r.ProjectId)?.Title ?? "";
        return (project, r.ThreadId is null && t.Messages.Count == 0 ? Tr("새 T3 스레드", "New T3 Thread") : t.Title);
    }

    /// What the bar of a T3 chat shows, to tell when it is to be drawn again.
    private string T3TitleKey(ChatThread t)
    {
        var (project, name) = T3Title(t);
        return project + "\n" + name + "\n" + t.Model + "\n" + t.T3!.ThreadId;
    }

    /// The T3 provider instance a model runs on, for its tooltip ("claudeAgent", an account's name).
    private static string? T3Instance(string model) => AiModels.T3Parts(model) is { } p ? Tr($"T3 계정 · {p.Instance}", $"T3 account · {p.Instance}") : null;

    /// The small T3 tag after the name.
    private static SmoothBorder Badge() => new()
    {
        Background = Theme.P.Key,
        CornerRadius = Radii.Control(5),
        Padding = new Thickness(5, 1, 5, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Theme.T("T3", 11, Theme.P.TextDim, Theme.Semi, false),
    };

    // ── a new T3 chat: its folder cards ────────────────────────────────────────────────────────

    /// A new T3 chat's empty page: 어느 폴더에서 일할까요? over a card per project T3 keeps and 폴더 없이; the picked one
    /// marked. Null for any other chat.
    private FrameworkElement? T3Empty(ChatThread t)
    {
        if (t.T3 is not { ThreadId: null } r) return null;
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 48, 0, 0), Width = 460 };
        var big = Theme.T(Tr("어느 폴더에서 일할까요?", "Which folder would you like to work in?"), 15, Theme.P.Text, Theme.Semi, false);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(big);
        var sub = Theme.T(Tr("T3에 등록된 프로젝트입니다 · 보내면 T3에 새 스레드가 생깁니다", "Projects registered in T3 · Sending a message creates a new thread in T3"), 12, Theme.P.TextFaint, Theme.Regular, false);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        sub.Margin = new Thickness(0, 6, 0, 16);
        sp.Children.Add(sub);
        if (T3.Projects.Count == 0 && T3.ListState is "loading" or "t3-off" or "failed")
        {
            sp.Children.Add(ToolUi.Empty(T3.ListState == "loading" ? Tr("T3의 폴더를 읽는 중…", "Loading folders from T3…") : Tr("T3에 닿지 못했어요. T3 Code가 켜져 있는지 보세요.", "Could not connect to T3. Make sure T3 Code is running.")));
            return sp;
        }
        var cards = new UniformGrid { Columns = 2 };
        foreach (var p in T3.Projects)
        {
            int count = T3.Rows.Count(x => x.ProjectId == p.Id);
            string about = (p.Root ?? "") + (count > 0 ? (count == 1 ? Tr(" · 스레드 1", " · 1 thread") : Tr($" · 스레드 {count}", $" · {count} threads")) : "");
            cards.Children.Add(FolderCard(G.Folder, p.Title, about, !r.Scratch && r.ProjectId == p.Id, () => PickFolder(t, p.Id)));
        }
        cards.Children.Add(FolderCard(G.Add, Tr("폴더 없이", "No folder"), Tr("빈 작업 공간(scratch)", "Empty scratch workspace"), r.Scratch, () => PickFolder(t, null)));
        sp.Children.Add(cards);
        return sp;
    }

    private void PickFolder(ChatThread t, string? project)
    {
        T3.Pick(t, project);
        chat.Show(t);
        Header();
        input.Focus();
    }

    private static SmoothBorder FolderCard(char glyph, string name, string about, bool on, Action click)
    {
        var col = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(glyph, 11, on ? Theme.P.Accent : Theme.P.TextDim);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 7, 0);
        head.Children.Add(g);
        head.Children.Add(Theme.T(name, 13, Theme.P.Text, Theme.Semi));
        col.Children.Add(head);
        var b = Theme.T(about, 11, Theme.P.TextFaint, Theme.Regular);
        b.Margin = new Thickness(0, 3, 0, 0);
        col.Children.Add(b);
        var card = new SmoothBorder
        {
            Background = on ? Theme.P.Selected : Theme.P.Card,
            BorderBrush = on ? Theme.P.Accent : Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Card(12),
            Padding = new Thickness(12, 9, 12, 10),
            Margin = new Thickness(4),
            Cursor = Cursors.Hand,
            Child = col,
            ToolTip = about,
        };
        if (!on)
        {
            card.MouseEnter += (_, _) => card.Background = Theme.P.Hover;
            card.MouseLeave += (_, _) => card.Background = Theme.P.Card;
        }
        card.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return card;
    }

    // ── the composer of a T3 chat ──────────────────────────────────────────────────────────────

    /// The send key is ■ (a click stops the turn): T3 works on the thread, no question waits and nothing is typed
    /// (typed words go into the turn). Never on an Antigravity thread (view-only).
    private bool T3Stops => thread.T3 is { ThreadId: not null, ViewOnly: false } && thread.Busy && thread.Messages[^1].Question is null && input.Text.Trim().Length == 0;

    private string NewHint(T3Ref r) => r.Scratch ? Tr("새 작업 공간에서 할 일을 적으세요", "Describe what to do in the scratch workspace")
        : T3.Projects.FirstOrDefault(p => p.Id == r.ProjectId)?.Title is { } name ? Tr($"{name}에서 할 일을 적으세요", $"Describe what to do in {name}")
        : Tr("T3에 맡길 일을 적으세요", "Describe a task for T3");

    /// The window's place in front tells T3Chats how often to read the open T3 thread.
    private void WatchT3() => T3.Watch(thread.T3 is not null ? thread : null, IsVisible && WindowState != WindowState.Minimized, IsActive);

    private void OnT3List()
    {
        if (Dispatcher.HasShutdownStarted) return;
        BuildList();
        if (thread.T3 is { ThreadId: null } && thread.Messages.Count == 0)
        {
            chat.Show(thread); // its folder cards
            Header();
        }
    }

    private void OnT3Note(ChatThread t, string note)
    {
        if (ReferenceEquals(t, thread)) ShowToast(note);
    }

    private void OnTurns() => Dispatcher.BeginInvoke(() => T3.Wake());
}
