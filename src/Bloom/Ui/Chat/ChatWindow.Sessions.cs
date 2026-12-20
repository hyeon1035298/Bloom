using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's left column: 찾기 and 새 대화, the [대화 | 실험실] switch (ChatWindow.Lab; while
/// 디자인 실험실 is on), a filter that opens on 찾기 or Ctrl+F, one list —
/// Bloom's chats (the groups (ChatWindow.Groups), then the others, newest first) and under them T3's projects with
/// their threads (ChatWindow.T3) — and the account chip at the foot (ChatWindow.Account). A row is one line: a dot while
/// its session runs, its name, who answers and when; hovering shows 세션 종료, ⋯ (groups, delete) and 삭제 (two clicks);
/// a conversation can be dragged onto a group.
internal sealed partial class ChatWindow
{
    private TextBox find = null!;
    private SmoothBorder findCard = null!;
    private readonly StackPanel list = new();
    private readonly ScrollViewer listScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Background = Brushes.Transparent };
    private readonly ContentControl running = new();
    private int listKey;
    private TextBlock findHint = null!;
    private SmoothBorder freshKey = null!;

    /// Segoe Fluent's "Edit" pen: the 새 대화 key at the top of the list.
    private const char NewGlyph = '';

    /// The list's bar: the window buttons (이슬), 찾기 and 새 대화.
    private readonly Grid sideHead = new() { Margin = new Thickness(16, 0, 8, 0) };
    private readonly Grid sidePanel = new();

    /// 이슬: the window buttons' squares in from the window's edge (their circles 16 in, as in the settings window);
    /// how far they sit above the bar's middle, their circles 18 from the window's top as in the settings window.
    private const double DewHeadInset = 12, DewLightsRise = 2;

    private FrameworkElement BuildSide()
    {
        var side = sidePanel;
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // [대화 | 실험실]
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // + 새 실험
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // the filter
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // (이슬: the window buttons,) then 찾기 and 새 대화 at the right
        var head = sideHead;
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var lights = chrome.Lights;
        lights.VerticalAlignment = VerticalAlignment.Center;
        lights.Margin = new Thickness(0, 0, 0, 2 * DewLightsRise); // centred: half the margin moves them
        head.Children.Add(lights);
        var search = SmallButton(G.Search, Tr("찾기 (Ctrl+F)", "Search (Ctrl+F)"), _ => ShowFind(findCard.Visibility != Visibility.Visible));
        search.Width = search.Height = 30;
        WindowChrome.SetIsHitTestVisibleInChrome(search, true); // 이슬: the bar is the window's caption
        Grid.SetColumn(search, 2);
        head.Children.Add(search);
        var fresh = SmallButton(NewGlyph, Tr("새 대화 (Ctrl+N)", "New chat (Ctrl+N)"), _ =>
        {
            if (labSide) NewExperiment();
            else Open(host.Chats.New());
        });
        freshKey = fresh;
        fresh.Width = fresh.Height = 30;
        WindowChrome.SetIsHitTestVisibleInChrome(fresh, true);
        Grid.SetColumn(fresh, 3);
        head.Children.Add(fresh);
        side.Children.Add(head);
        var switchRow = BuildSideSwitch();
        Grid.SetRow(switchRow, 1);
        side.Children.Add(switchRow);
        var newRow = BuildNewExperimentKey();
        Grid.SetRow(newRow, 2);
        side.Children.Add(newRow);

        // the filter, built like the settings window's
        var bar = new Grid { Margin = new Thickness(10, 0, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = Theme.Glyph(G.Search, 12, Theme.P.TextFaint);
        glyph.Margin = new Thickness(0, 0, 8, 0);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(glyph);
        find = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        var placeholder = findHint = Theme.T(Tr("대화와 스레드 찾기", "Search chats and threads"), 13, Theme.P.TextFaint);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        var boxHost = new Grid();
        boxHost.Children.Add(placeholder);
        boxHost.Children.Add(find);
        Grid.SetColumn(boxHost, 1);
        bar.Children.Add(boxHost);
        var pick = SmallButton(G.Check, Tr("여러 개 골라서 지우기 (Ctrl+클릭)", "Select multiple to delete (Ctrl+Click)"), _ =>
        {
            if (selecting) EndSelect();
            else StartSelect();
        });
        pick.Margin = new Thickness(4, 0, 3, 0);
        Grid.SetColumn(pick, 2);
        bar.Children.Add(pick);
        findCard = new SmoothBorder
        {
            Height = 32,
            CornerRadius = Radii.Control(8, 32),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(10, 0, 10, 6),
            Child = bar,
            Cursor = Cursors.IBeam,
            Visibility = Visibility.Collapsed,
        };
        findCard.MouseLeftButtonDown += (_, _) => find.Focus();
        Grid.SetRow(findCard, 3);
        side.Children.Add(findCard);
        find.TextChanged += (_, _) =>
        {
            placeholder.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (T3.Present && !labSide) FindOnT3();
            BuildList();
        };
        find.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (labSide)
            {
                if (LabMatches().FirstOrDefault() is { } session) OpenSession(session);
            }
            else if (Matches().FirstOrDefault() is { } first) Open(first);
            else if (T3.Present && T3Matches().FirstOrDefault() is { } row) Open(T3.Chat(row));
            e.Handled = true;
        };
        find.LostKeyboardFocus += (_, _) =>
        {
            if (find.Text.Length == 0 && !selecting) findCard.Visibility = Visibility.Collapsed;
        };

        listScroll.Content = list;
        listScroll.Template = Launcher.ThinScroll();
        list.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(listScroll, 4);
        side.Children.Add(listScroll);
        Grid.SetRow(running, 5);
        side.Children.Add(running);
        var account = AccountArea();
        Grid.SetRow(account, 6);
        side.Children.Add(account);
        return side;
    }

    /// The filter opens (Ctrl+F, 찾기) with the cursor in it; closing it clears it.
    private void ShowFind(bool show)
    {
        findCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            find.Focus();
            find.SelectAll();
        }
        else if (find.Text.Length > 0) find.Clear();
    }

    private IEnumerable<ChatThread> Matches()
    {
        var q = new Query(find.Text);
        return host.Chats.Threads.Where(t => q.IsEmpty || Matcher.Score(q, new MatchTarget(t.Title)) > 0);
    }

    private static string NameOf(ChatThread t) => t.Messages.Count == 0 ? Tr("새 대화", "New chat") : t.Title;

    /// Did anything the list shows change (a message, an answer starting or ending, a new title)? Streaming text doesn't.
    private bool ListChanged()
    {
        var h = new HashCode();
        h.Add(host.Chats.Threads.Count);
        foreach (var t in host.Chats.Threads)
        {
            h.Add(t.Id);
            h.Add(t.Messages.Count);
            h.Add(t.Busy);
            h.Add(t.Title);
            h.Add(t.Group);
        }
        int key = h.ToHashCode();
        if (key == listKey) return false;
        listKey = key;
        return true;
    }

    private void BuildList()
    {
        if (renaming is not null) return; // a group's name is being typed; EndRename builds the list
        ListChanged(); // the key of what is drawn now
        list.Children.Clear();
        headers.Clear();
        if (labSide)
        {
            BuildLabList();
            Running();
            return;
        }
        var q = new Query(find.Text);
        bool filtering = !q.IsEmpty;
        if (!filtering) DraftRows();
        bool Hit(ChatThread t) => !filtering || Matcher.Score(q, new MatchTarget(t.Title)) > 0;
        // the conversation being written that isn't saved yet shows where it will be
        var all = host.Chats.Threads.Contains(thread) || thread.T3 is not null ? host.Chats.Threads : host.Chats.Threads.Prepend(thread).ToList();
        int shown = 0;
        bool t3First = IsT3Chat && T3.Present && !filtering;
        if (t3First)
        {
            if (thread.T3 is null && T3Chats.IsDraft(thread))
            {
                list.Children.Add(Item(thread, null));
                all = all.Where(t => !ReferenceEquals(t, thread)).ToList();
            }
            BuildT3List();
        }

        // the groups first, in the order they were made; while filtering, those with a match (or a matching name)
        var groups = new List<UIElement>();
        foreach (var g in host.Chats.Groups)
        {
            bool named = filtering && Matcher.Score(q, new MatchTarget(g.Name)) > 0;
            var inside = all.Where(t => t.Group == g.Id && (named || Hit(t))).ToList();
            if (filtering && !named && inside.Count == 0) continue;
            groups.Add(GroupHeader(g, all.Count(t => t.Group == g.Id), filtering));
            if (g.Folded && !filtering) continue;
            foreach (var t in inside) groups.Add(Item(t, g));
            if (inside.Count == 0) groups.Add(EmptyGroup(g));
            shown += inside.Count;
        }
        list.Children.Add(GroupsLabel());
        foreach (var el in groups) list.Children.Add(el);

        // then the others, newest first (each row says when)
        foreach (var t in all.Where(t => t.Group is null && Hit(t)))
        {
            list.Children.Add(Item(t, null));
            shown++;
        }
        if (filtering ? shown == 0 : host.Chats.Threads.Count == 0 && !t3First)
        {
            var none = Theme.T(Core.Hangul.KeepAll(filtering ? Tr("검색된 대화 없음", "No matching chats") : Tr("Tab으로 물어본 대화도 여기에 저장됩니다", "Chats started with Tab are also saved here")), 12, Theme.P.TextFaint, null, false);
            none.TextWrapping = TextWrapping.Wrap;
            none.Margin = new Thickness(18, 6, 18, 4);
            list.Children.Add(none);
        }
        if (!t3First && T3.Present) BuildT3List();
        Running();
    }

    /// One conversation on one line: a dot while its session runs (a ring while it answers), its name, who answers and
    /// when (the buttons take their place under the pointer). In a group it sits indented under the group's line (and
    /// carries the group for a drop).
    private SmoothBorder Item(ChatThread t, ChatGroup? group)
    {
        bool on = ReferenceEquals(t, thread), live = host.Chats.IsLive(t);
        bool filled = on && UiStyle.Dew; // 이슬: the open one filled with the selection shade, its words and marks OffWhite
        Brush ink = filled ? Palette.OffWhiteBrush : Theme.P.Text, faint = filled ? Palette.OffWhiteBrush : Theme.P.TextFaint, mark = filled ? Palette.OffWhiteBrush : Theme.P.Accent;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (t.Busy || live)
        {
            var dot = new Ellipse { Width = 7, Height = 7, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            if (t.Busy)
            {
                dot.Stroke = mark;
                dot.StrokeThickness = 1.6;
                dot.ToolTip = Tr("답하는 중", "Replying");
            }
            else
            {
                dot.Fill = mark;
                dot.ToolTip = Tr("세션 실행 중 · 바로 답변 가능", "Session active · Ready to reply immediately");
            }
            g.Children.Add(dot);
        }
        var title = Theme.T(NameOf(t), 13, ink, on ? Theme.Semi : Theme.Regular);
        if (IsT3Chat && t.Messages.Count == 0 && !t.Busy && !live) g.Children.Add(Theme.Glyph(NewGlyph, 11, faint));
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        g.Children.Add(title);
        string sub = t.Busy ? Tr("답하는 중", "Replying") : ShortWho(t.Model) + " · " + Engine.Ago(DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime);
        var meta = Theme.T(sub, 11, faint, Theme.Regular, false);
        if (IsT3Chat) meta.Visibility = Visibility.Collapsed;
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Margin = new Thickness(8, 1, 0, 0);
        Grid.SetColumn(meta, 2);
        g.Children.Add(meta);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Visibility = Visibility.Collapsed };
        if (live) buttons.Children.Add(SmallButton(G.Stop, Tr("세션 종료 — 대화는 유지됩니다", "End session — keeps chat history"), b => EndSession(t)));
        buttons.Children.Add(SmallButton(More, Tr("그룹으로 옮기기 · 더보기", "Move to group · More"), b => menu.Open(ThreadActions(t, b), b)));
        if (host.Chats.Threads.Contains(t))
        {
            bool armed = false;
            buttons.Children.Add(SmallButton(G.Delete, Tr("대화 삭제", "Delete chat"), b =>
            {
                if (!armed)
                {
                    armed = true;
                    ((TextBlock)b.Child).Foreground = Theme.P.Danger;
                    b.ToolTip = Tr("한 번 더 누르면 삭제됩니다.", "Click again to delete.");
                    ShowToast(Tr("한 번 더 누르면 대화가 삭제됩니다.", "Click again to delete this chat."));
                    return;
                }
                host.DeleteThread(t);
            }));
        }
        if (filled)
            foreach (var b in buttons.Children.OfType<SmoothBorder>())
                if (b.Child is TextBlock glyph) glyph.Foreground = Palette.OffWhiteBrush;
        Grid.SetColumn(buttons, 3);
        g.Children.Add(buttons);
        FrameworkElement content = g;
        if (selecting && host.Chats.Threads.Contains(t))
        {
            var row = new DockPanel();
            var box = Box(picked.Contains(t.Id));
            DockPanel.SetDock(box, Dock.Left);
            row.Children.Add(box);
            row.Children.Add(g);
            content = row;
        }

        double inset = UiStyle.Dew ? DewTones.SideInset : 8;
        var item = new SmoothBorder
        {
            Height = 32,
            CornerRadius = Radii.Row(8),
            Margin = new Thickness(inset, 0, inset, 0),
            Padding = new Thickness(group is null ? 10 : 26, 0, 6, 0),
            Background = on ? Theme.P.Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = content,
            Tag = group,
            ToolTip = IsT3Chat && t.Messages.Count > 0 ? NameOf(t) + "\n" + sub : NameOf(t),
        };
        if (filled) DewTones.Select(item, true);
        item.MouseEnter += (_, _) =>
        {
            if (!on) item.Background = Theme.P.Hover;
            if (selecting) return;
            buttons.Visibility = Visibility.Visible;
            meta.Visibility = Visibility.Collapsed;
        };
        item.MouseLeave += (_, _) =>
        {
            if (!on) item.Background = Brushes.Transparent;
            buttons.Visibility = Visibility.Collapsed;
            meta.Visibility = IsT3Chat ? Visibility.Collapsed : Visibility.Visible;
        };
        // a click opens it; pressed and moved, it is dragged (onto a group, or out of one)
        Point? press = null;
        item.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(item);
        item.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } p || selecting || e.LeftButton != MouseButtonState.Pressed || !host.Chats.Threads.Contains(t)) return;
            var at = e.GetPosition(item);
            if (Math.Abs(at.X - p.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - p.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            press = null;
            item.Opacity = 0.5;
            DragDrop.DoDragDrop(item, new DataObject(ThreadFormat, t.Id), DragDropEffects.Move);
            item.Opacity = 1;
            Mark(null);
        };
        item.MouseLeftButtonUp += (_, e) =>
        {
            if (press is null) return;
            press = null;
            if (selecting) Toggle(t);
            else if (PickClick) StartSelect(t);
            else Open(t);
            e.Handled = true;
        };
        item.MouseRightButtonUp += (_, e) =>
        {
            menu.Open(ThreadActions(t, null));
            e.Handled = true;
        };
        return item;
    }

    /// A row's model, short: the model's own name without its company (the chip and the account say that).
    private static string ShortWho(string model) => AiModels.Name(AiModels.Normalize(model));

    private static SmoothBorder SmallButton(char glyph, string tip, Action<SmoothBorder> click)
    {
        var icon = Theme.Glyph(glyph, 12, Theme.P.TextDim);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var b = new SmoothBorder { Width = 26, Height = 26, CornerRadius = Radii.Control(7, 26), Background = Brushes.Transparent, Child = icon, ToolTip = tip, Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Key;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click(b);
            e.Handled = true;
        };
        return b;
    }

    /// Over the account chip while picking chats to delete: the select bar (ChatWindow.Select). The open sessions and
    /// 모두 종료 live in the account list (ChatWindow.Account).
    private void Running()
    {
        if (selecting) SelectBar();
        else running.Content = null;
        PaintAccount();
    }
}
