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
        var n = Theme.T(name, 13, IsT3Chat ? Theme.P.Text : Theme.P.TextDim, IsT3Chat ? Theme.Medium : Theme.Regular);
        n.VerticalAlignment = VerticalAlignment.Center;
        if (IsT3Chat)
        {
            var folder = Theme.Glyph(G.Folder, 12, Theme.P.TextDim);
            folder.HorizontalAlignment = HorizontalAlignment.Left;
            folder.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(folder, 1);
            g.Children.Add(folder);
            n.Margin = new Thickness(19, 0, 0, 0);
        }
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
        if (IsT3Chat) meta.Visibility = Visibility.Collapsed;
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
            ToolTip = name + (IsT3Chat ? "\n" + sub : "") + (row.Settled ? "\n" + Tr("T3에서 끝난 스레드", "Settled thread in T3") : ""),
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
            meta.Visibility = IsT3Chat ? Visibility.Collapsed : Visibility.Visible;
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

    /// The project and connection share one tag beside the title; once launched, the destination is fixed.
    private void T3Header()
    {
        var r = thread.T3!;
        if (T3Chats.IsDraft(thread) && thread.Model == AiModels.T3Unset && T3.Models().FirstOrDefault() is { } first)
            thread.Model = first;
        var (_, name) = T3Title(thread);
        shownTitle = T3TitleKey(thread);
        title.Text = name;
        where.Text = "";
        titleBadge.Content = T3Badge(thread);
        tools.Children.Clear();
        if (r.ThreadId is not null)
        {
            tools.Children.Add(OpenT3Button(r.ThreadId));
            if (T3.Rows.Find(x => x.Id == r.ThreadId) is { } row)
                tools.Children.Add(SmallButton(More, Tr("스레드 메뉴", "Thread menu"), b => menu.Open(T3Actions(row), b)));
        }
    }

    /// A T3 thread's model, reasoning level and permission mode (shown only).
    private void T3Chips()
    {
        bool can = thread.T3 is not { ViewOnly: true } && T3Allowed;
        string label = T3.ModelLabel(thread.Model);
        chips.Children.Add(Chip(label, ProviderLogo(thread.Model), "model", can ? OpenT3Models : null,
            can ? Tr("모델 (Ctrl+M)", "Model (Ctrl+M)") + "\n" + label : T3Instance(thread.Model)));
        if (can && T3.EffortsFor(thread.Model, thread) is { Current: { } level })
        {
            chips.Children.Add(ChipRule());
            chips.Children.Add(Chip(T3ModelMenu.OptionName(level), null, "effort", OpenT3Models, Tr("생각 수준 (Ctrl+E)", "Thinking effort (Ctrl+E)")));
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

    private T3ModelMenu? t3Menu;

    private void OpenT3Models(FrameworkElement chip)
    {
        if (checkingSend || t3Menu?.Applying == true || thread.T3 is { ViewOnly: true }) return;
        if (t3Menu is { IsOpen: true }) { t3Menu.Cancel(); return; }
        t3Menu?.Cancel();
        var t = thread;
        t3Menu = new T3ModelMenu(T3, t, quick: false,
            () => IsVisible && ReferenceEquals(thread, t) && IsT3Chat && T3Allowed, ShowToast, Header, FocusComposer);
        t3Menu.Ended += menu => { if (ReferenceEquals(t3Menu, menu)) t3Menu = null; };
        _ = t3Menu.Open(chips);
    }

    /// A T3 chat's bar: its project (폴더 없이 for a new scratch one) and its name.
    private (string Project, string Name) T3Title(ChatThread t)
    {
        var r = t.T3!;
        string project = T3ProjectName(t);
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

    // ── a new T3 chat: its folder cards ────────────────────────────────────────────────────────

    /// Centered in the conversation area; the project list scrolls independently on a small window.
    private FrameworkElement? T3Empty(ChatThread t)
    {
        if (!T3Chats.IsDraft(t)) return null;
        string? key = T3.ProjectKey(t);
        var sp = new StackPanel { MaxWidth = 398, Margin = new Thickness(8, 0, 8, 0) };
        var big = Theme.T(Tr("어느 폴더에서 일할까요?", "Which folder would you like to work in?"), 16, Theme.P.Text, Theme.Semi, false);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        big.Margin = new Thickness(0, 0, 0, 16);
        big.ToolTip = Tr("T3에 등록된 프로젝트입니다 · 보내면 T3에 새 스레드가 생깁니다", "Projects registered in T3 · Sending a message creates a new thread in T3");
        sp.Children.Add(big);
        if (T3.Projects.Count == 0 && T3.ListState is "loading" or "t3-off" or "failed")
        {
            sp.Children.Add(ToolUi.Empty(T3.ListState == "loading" ? Tr("T3의 폴더를 읽는 중…", "Loading folders from T3…") : Tr("T3에 닿지 못했어요. T3 Code가 켜져 있는지 보세요.", "Could not connect to T3. Make sure T3 Code is running.")));
            return sp;
        }
        var rows = new StackPanel();
        foreach (var p in T3.ProjectOrder())
        {
            int count = T3.Rows.Count(x => x.ProjectId == p.Id);
            string detail = count == 0 ? "" : count == 1 ? Tr(" · 스레드 1", " · 1 thread") : Tr($" · 스레드 {count}", $" · {count} threads");
            var row = FolderCard(G.Folder, p.Title, p.Root ?? "", key == p.Id, () => PickFolder(t, p.Id));
            row.ToolTip = p.Title + detail + "\n" + p.Root;
            rows.Children.Add(row);
        }
        var projects = new ScrollViewer
        {
            Content = rows,
            MaxHeight = 190,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
            Focusable = false,
        };
        sp.Children.Add(projects);
        sp.Children.Add(FolderCard(G.Add, Tr("폴더 없이", "No folder"), Tr("빈 작업 공간(scratch)", "Empty scratch workspace"),
            key == T3Chats.ScratchKey, () => PickFolder(t, null)));
        if (rows.Children.Count > 5 && key is not null)
        {
            int at = T3.ProjectOrder().ToList().FindIndex(p => p.Id == key);
            if (at >= 5) projects.ScrollToVerticalOffset(38 * (at - 4));
        }
        return sp;
    }

    private void PickFolder(ChatThread t, string? project)
    {
        if (!ReferenceEquals(t, thread) || !T3Chats.IsDraft(t) || checkingSend ||
            project is not null && T3.Projects.All(p => p.Id != project)) return;
        T3.Pick(t, project);
        chat.Show(t);
        Header();
        input.Focus();
    }

    private static SmoothBorder FolderCard(char glyph, string name, string about, bool on, Action click)
    {
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        var icon = Theme.Glyph(glyph, 13, Theme.P.TextDim);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        line.Children.Add(icon);
        var title = Theme.T(name, 13, Theme.P.Text, Theme.Medium);
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        line.Children.Add(title);
        var path = Theme.T(about, 11.5, Theme.P.TextDim);
        path.VerticalAlignment = VerticalAlignment.Center;
        path.HorizontalAlignment = HorizontalAlignment.Right;
        path.Margin = new Thickness(5, 0, 0, 0);
        Grid.SetColumn(path, 2);
        line.Children.Add(path);
        if (on)
        {
            var tick = Theme.Glyph(G.Check, 11, Theme.P.Text);
            tick.VerticalAlignment = VerticalAlignment.Center;
            tick.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tick, 3);
            line.Children.Add(tick);
        }
        var fill = on ? Theme.P.Key : Brushes.Transparent;
        var card = new SmoothBorder
        {
            Height = 36,
            Background = fill,
            BorderBrush = on ? Theme.P.EdgeStrong : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Row(8),
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(2, 1, 2, 1),
            Cursor = Cursors.Hand,
            Child = line,
            ToolTip = about,
            Focusable = true,
        };
        System.Windows.Automation.AutomationProperties.SetName(card, name + " " + about);
        card.MouseEnter += (_, _) => card.Background = Theme.P.Hover;
        card.MouseLeave += (_, _) => card.Background = fill;
        card.GotKeyboardFocus += (_, _) => card.BorderBrush = Theme.P.Accent;
        card.LostKeyboardFocus += (_, _) => card.BorderBrush = on ? Theme.P.EdgeStrong : Brushes.Transparent;
        card.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            click();
        };
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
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
        if (!IsT3Chat) return;
        if (T3Chats.IsDraft(thread))
        {
            T3.SyncDraft(thread);
            if (input.Text.Length > 0 || files.Count > 0) T3.HoldProject(thread);
            chat.Show(thread);
        }
        if (T3Chats.IsDraft(thread) || shownTitle != (thread.T3 is null ? BloomTitleKey(thread) : T3TitleKey(thread))) Header();
    }

    private void OnT3Note(ChatThread t, string note)
    {
        if (ReferenceEquals(t, thread)) ShowToast(note);
    }

    private void OnTurns() => Dispatcher.BeginInvoke(() => T3.Wake());
}
