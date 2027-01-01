using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The chat window's list: 최근 대화 (what is still being written, the user's groups (ChatWindow.Groups), then the others,
/// newest first) and under it T3 프로젝트 with its threads (ChatWindow.T3). A row is one line (SideRow): the AI's mark, or
/// a ring while it answers and an orange dot while it waits on the user; its name; when it was last used. Who answers is on
/// its tooltip; 세션 종료, ⋯ (groups, delete) and 삭제 (two clicks) come under the pointer; it can be dragged onto a group.
internal sealed partial class ChatWindow
{
    private int listKey;
    private SideRow? openRow;

    /// How many conversations are listed until 더 보기 where T3's projects follow them, so that those stay in reach.
    private const int RecentShown = 12;

    private bool recentWhole;

    private IEnumerable<ChatThread> Matches()
    {
        var q = new Query(find.Text);
        return host.Chats.Threads.Where(t => q.IsEmpty || Matcher.Score(q, new MatchTarget(t.Title)) > 0);
    }

    private static string NameOf(ChatThread t) => t.MessageCount == 0 ? Tr("새 대화", "New chat") : t.Title;

    /// Did anything the list shows change (a message, an answer starting or ending, a question, a new title)? Streaming
    /// text doesn't.
    private bool ListChanged()
    {
        var h = new HashCode();
        h.Add(host.Chats.Threads.Count);
        foreach (var t in host.Chats.Threads)
        {
            h.Add(t.Id);
            h.Add(t.MessageCount);
            h.Add(t.Busy);
            h.Add(Engine.Waits(t));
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
        if (renaming is not null) return; // a name is being typed on its row; its end builds the list
        var focus = list.IsKeyboardFocusWithin ? list.Children.OfType<SideRow>().FirstOrDefault(r => r.IsKeyboardFocusWithin)?.FocusKey : null;
        ListChanged(); // the key of what is drawn now
        list.Children.Clear();
        headers.Clear();
        openRow = null;
        list.Choose(null, null);
        listTurns = false;
        if (labSide) return; // hidden: it is drawn again when the conversations come back
        var q = new Query(find.Text);
        bool filtering = !q.IsEmpty;
        bool Hit(ChatThread t) => !filtering || Matcher.Score(q, new MatchTarget(t.Title)) > 0;
        // a first message on its way is not saved yet; it is listed where it will be
        var all = host.Chats.Threads.Contains(thread) || thread.T3 is not null || thread.Messages.Count == 0 ? host.Chats.Threads : host.Chats.Threads.Prepend(thread).ToList();
        list.Children.Add(SideHead.Make(Tr("최근 대화", "Recent chats"), SmallButton(G.Add, Tr("새 그룹", "New group"), _ => NewGroup()), first: true));
        if (!filtering) DraftRows();
        int shown = 0;

        // the groups first, in the order they were made; while filtering, those with a match (or a matching name)
        foreach (var g in host.Chats.Groups)
        {
            bool named = filtering && Matcher.Score(q, new MatchTarget(g.Name)) > 0;
            var inside = all.Where(t => t.Group == g.Id && (named || Hit(t))).ToList();
            if (filtering && !named && inside.Count == 0) continue;
            list.Children.Add(GroupHeader(g, all.Count(t => t.Group == g.Id), filtering));
            if (g.Folded && !filtering) continue;
            foreach (var t in inside) list.Children.Add(Item(t, g));
            if (inside.Count == 0) list.Children.Add(EmptyGroup(g));
            shown += inside.Count;
        }

        // then the others, newest first
        var others = all.Where(t => t.Group is null && Hit(t)).ToList();
        int open = others.FindIndex(t => ReferenceEquals(t, thread));
        bool whole = recentWhole || filtering || selecting || !T3.Present || others.Count <= RecentShown + 1 || open >= RecentShown;
        foreach (var t in whole ? others : others.Take(RecentShown)) list.Children.Add(Item(t, null));
        if (!whole)
            list.Children.Add(MoreLink(Tr($"{others.Count - RecentShown}개 더 보기", $"Show {others.Count - RecentShown} more"), others[RecentShown], () =>
            {
                recentWhole = true;
                BuildList();
            }));
        shown += others.Count;
        if (filtering ? shown == 0 : host.Chats.Threads.Count == 0)
            list.Children.Add(Note(filtering ? Tr("검색된 대화 없음", "No matching chats") : Tr("Tab으로 물어본 대화도 여기에 저장됩니다", "Chats started with Tab are also saved here")));
        if (T3.Present) BuildT3List();
        list.Choose(openRow, thread.T3?.ThreadId ?? (object)thread);
        if (listFade is not null && listFade.Moving != listTurns)
        {
            listFade.Moving = listTurns;
            listFade.Refresh();
        }
        Running();
        PaintNewPage(); // the conversations it offers to go on with
        // Async updates and ticking a row rebuild the list. Never transfer the next key to another conversation.
        if (focus is not null)
        {
            var again = list.Children.OfType<SideRow>().FirstOrDefault(r => Equals(r.FocusKey, focus));
            if (again is not null) again.Focus();
            else if (finder.IsOpen) find.Focus();
            else input.Focus();
        }
    }

    /// Words in the list's place where it has no rows.
    private static TextBlock Note(string words)
    {
        var note = Theme.T(Hangul.KeepAll(words), SideSpace.End, Theme.P.TextOnFrame, null, false);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(SideSpace.Side, 4, SideSpace.Side, 4);
        return note;
    }

    /// The open conversation's row in sight, once the list just built is laid out, with what stands over and under it: a
    /// row at the list's edge would look cut off, and the first one's head stay out of sight.
    private void ShowOpenRow() => Dispatcher.BeginInvoke(() =>
    {
        if (openRow is { } row) row.BringIntoView(new Rect(0, -SideSpace.Row, row.ActualWidth, row.ActualHeight + 2 * SideSpace.Row));
    }, DispatcherPriority.Loaded);

    /// A row of the list as it was built last has a ring that turns.
    private bool listTurns;

    /// The ring of what works.
    private WorkRing Ring() => Turning(new(14, 2, Theme.P.Text));

    private WorkRing Turning(WorkRing ring)
    {
        listTurns = true;
        return ring;
    }

    /// The dot of what waits on the user.
    private static Ellipse WaitDot() => new() { Width = 8, Height = 8, Fill = Theme.P.DockDot };

    /// The AI's mark before a conversation's name.
    private static FrameworkElement RowMark(string? kind) => AiMark.Of(kind, SideSpace.Mark);

    /// The AI's mark; a dot in the accent at its corner while the conversation's session is open.
    private static FrameworkElement ThreadMarkOf(ChatThread t, bool live)
    {
        var mark = RowMark(AiMark.KindOf(t.Model));
        if (!live) return mark;
        var box = new Grid { Width = SideSpace.Lead, Height = SideSpace.Lead };
        box.Children.Add(mark);
        box.Children.Add(new Ellipse { Width = LiveDot, Height = LiveDot, Fill = Theme.P.Accent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -2) });
        return box;
    }

    private const double LiveDot = 6;

    /// One conversation. In a group it stands in under the group's line (and carries the group for a drop).
    private SideRow Item(ChatThread t, ChatGroup? group)
    {
        bool on = ReferenceEquals(t, thread), live = host.Chats.IsLive(t), waits = Engine.Waits(t), saved = host.Chats.Threads.Contains(t);
        string when = Engine.Ago(DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime);
        FrameworkElement lead = selecting && saved ? Box(picked.Contains(t.Id)) : waits ? WaitDot() : t.Busy ? Ring() : ThreadMarkOf(t, live);
        var says = SideRow.End(waits ? TaskTone.Reply : t.Busy ? TaskTone.Running : when, waits ? TaskTone.WaitingInk : t.Busy ? TaskTone.RunningInk : null);
        FrameworkElement end = says;
        var item = new SideRow(lead, SideRow.Title(NameOf(t)), end, group is null ? 0 : SideSpace.Inside)
        {
            Tag = group,
            ToolTip = NameOf(t) + "\n" + ShortWho(t.Model) + ", " + when + (live && !t.Busy ? "\n" + Tr("세션이 열려 있어 바로 답합니다", "Session open, replies right away") : ""),
            Chosen = on,
        };
        if (on) openRow = item;
        if (!selecting) item.Actions = () => ItemTools(t, saved);
        item.TakeKeyboard(() =>
        {
            if (selecting) Toggle(t);
            else Open(t);
        }, t, selecting && saved ? () => picked.Contains(t.Id) : null);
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
            draggedThread = t; // only a drag from this list can move a conversation
            try
            {
                DragDrop.DoDragDrop(item, new DataObject(ThreadFormat, t.Id), DragDropEffects.Move);
            }
            finally
            {
                draggedThread = null;
                item.Opacity = 1;
                Mark(null);
            }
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

    /// What a conversation's row offers under the pointer.
    private List<SmoothBorder> ItemTools(ChatThread t, bool saved)
    {
        var buttons = new List<SmoothBorder>();
        if (host.Chats.IsLive(t)) buttons.Add(SmallButton(G.Stop, Tr("세션 종료 (대화 기록은 유지됩니다)", "End session (keeps chat history)"), _ => EndSession(t)));
        buttons.Add(SmallButton(More, Tr("그룹으로 옮기기, 더보기", "Move to group, more"), b => menu.Open(ThreadActions(t, b), b)));
        if (!saved) return buttons;
        bool armed = false;
        buttons.Add(SmallButton(G.Delete, Tr("대화 삭제", "Delete chat"), b =>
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
        return buttons;
    }

    /// A row's model, short: the model's own name without its company (the chip and the account say that).
    private static string ShortWho(string model) => AiModels.Name(AiModels.Normalize(model));

    /// `on`: whether what it turns on is on now, which its plane and its icon tell (Restyle once that changed).
    private static SmoothBorder SmallButton(char glyph, string tip, Action<SmoothBorder> click, Func<bool>? on = null)
    {
        bool On() => on?.Invoke() == true;
        Brush Rest() => On() ? Theme.P.SegOn : Brushes.Transparent;
        var icon = Theme.Glyph(glyph, on is null ? 12 : 14, Theme.P.TextDim); // a glyph of several lines is a blur at the usual size
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        InvokeBorder b = null!;
        b = new InvokeBorder(() => click(b)) { Width = 26, Height = 26, Role = () => Radii.Control(26), Child = icon, ToolTip = tip, Cursor = Cursors.Hand, IsOn = on };
        b.TakeKeyboard();
        b.Look = x =>
        {
            x.Background = Rest();
            icon.Foreground = On() ? Theme.P.Text : Theme.P.TextDim;
        };
        b.MouseEnter += (_, _) => b.Background = On() ? Theme.P.SegOn : Theme.P.Key;
        b.MouseLeave += (_, _) => b.Background = Rest();
        b.MouseLeftButtonUp += (_, e) =>
        {
            click(b);
            e.Handled = true;
        };
        return b;
    }

    /// Over the account while picking chats to delete: the select bar (ChatWindow.Select). The open sessions and
    /// 모두 종료 live in the account list (ChatWindow.Account).
    private void Running()
    {
        if (selecting) SelectBar();
        else running.Content = null;
        severalKey.Restyle();
        PaintAccount();
    }
}
