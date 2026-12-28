using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// Groups in the chat window's list: a line per group (click folds it; hover shows + 새 대화 and ⋯), its conversations
/// under it. Made with the + at the head of the list, named in place; conversations go in by dragging or from their ⋯ /
/// right-click menu. Deleting a group keeps its conversations.
internal sealed partial class ChatWindow
{
    private const string ThreadFormat = "Bloom.ChatThread";
    private ChatThread? draggedThread;
    private const char More = '\uE712', Rename = '\uE8AC', Out = '\uE72B';

    /// A group's name is this long at most.
    private const int GroupNameMost = 40;

    private readonly PopupMenu menu = new();
    private readonly Dictionary<string, SideRow> headers = new();
    private TextBox? renaming;
    private string? renamingId;
    private SideRow? dropMark;

    private SideRow GroupHeader(ChatGroup group, int count, bool filtering)
    {
        bool open = !group.Folded || filtering;
        FrameworkElement name;
        if (renamingId == group.Id)
        {
            var box = new NameBox(group.Name, GroupNameMost, (keep, typed) => EndRename(group, keep, typed));
            renaming = box.Box;
            name = box;
        }
        else name = SideRow.Title(group.Name, Theme.P.TextDim);
        FrameworkElement lead = selecting ? Box(picked.Contains(GroupKey(group))) : FoldMark(open);
        var header = new SideRow(lead, name, SideRow.End(count.ToString()))
        {
            Tag = group,
            ToolTip = group.Name + (open ? "" : "\n" + Tr("눌러서 펼치기", "Click to expand")),
        };
        if (renamingId is null && !selecting)
            header.Actions = () =>
            [
                SmallButton(G.Add, Tr("이 그룹에서 새 대화", "New chat in this group"), _ => Open(NewIn(group))),
                SmallButton(More, Tr("그룹 메뉴", "Group menu"), b => menu.Open(GroupActions(group), b)),
            ];
        if (renamingId is null && (!filtering || selecting))
            header.TakeKeyboard(() =>
            {
                if (selecting) Toggle(group);
                else host.Chats.Fold(group, !group.Folded);
            }, group, selecting ? () => picked.Contains(GroupKey(group)) : () => !group.Folded);
        header.MouseLeftButtonUp += (_, e) =>
        {
            if (renaming is not null) return;
            if (selecting) Toggle(group);
            else if (PickClick) StartSelect(g: group);
            else if (!filtering) host.Chats.Fold(group, !group.Folded);
            e.Handled = true;
        };
        header.MouseRightButtonUp += (_, e) =>
        {
            menu.Open(GroupActions(group));
            e.Handled = true;
        };
        headers[group.Id] = header;
        return header;
    }

    /// Under a group without conversations: how one gets in.
    private static Border EmptyGroup(ChatGroup group)
    {
        var note = Note(Tr("대화를 끌어다 놓거나 더보기에서 추가합니다", "Drag chats here or add them via ⋯"));
        note.Margin = new Thickness(0);
        return new Border { Child = note, Padding = new Thickness(SideSpace.Side + SideSpace.Lead + SideSpace.Gap, 2, SideSpace.Side, 8), Background = Brushes.Transparent, Tag = group };
    }

    private ChatThread NewIn(ChatGroup group)
    {
        var t = host.Chats.New();
        t.Group = group.Id; // listed (and saved) in the group once it has a message
        if (group.Folded) host.Chats.Fold(group, false);
        return t;
    }

    private void NewGroup() => StartRename(host.Chats.NewGroup());

    /// The group's name becomes a text field (Enter keeps, Esc leaves it as it was).
    private void StartRename(ChatGroup group)
    {
        if (renaming is not null) return;
        find.Clear();
        renamingId = group.Id;
        BuildList();
        headers.GetValueOrDefault(group.Id)?.BringIntoView();
    }

    private void EndRename(ChatGroup group, bool keep, string typed)
    {
        if (renaming is not { } box) return;
        bool typing = box.IsKeyboardFocused; // Enter or Esc; a click elsewhere keeps its own focus
        renaming = null;
        renamingId = null;
        if (keep) host.Chats.Rename(group, typed); // GroupsChanged rebuilds the list when the name changed
        BuildList();
        Header();
        if (typing) input.Focus();
    }

    // ── menus ───────────────────────────────────────────────────────────────────────────────────
    private List<ActionItem> GroupActions(ChatGroup group) => new()
    {
        new() { Title = Tr("이 그룹에서 새 대화", "New chat in this group"), Glyph = G.Add, Run = () => Open(NewIn(group)) },
        new() { Title = Tr("이름 바꾸기", "Rename"), Glyph = Rename, Run = () => StartRename(group) },
        new() { Title = Tr("여러 개 고르기", "Select multiple"), Glyph = G.Several, Run = () => StartSelect(g: group) },
        new() { Title = "" },
        new()
        {
            Title = Tr("그룹 삭제", "Delete group"),
            Note = Tr("대화는 유지", "Chats are kept"),
            Glyph = G.Delete,
            Danger = true,
            Run = () =>
            {
                host.Chats.DeleteGroup(group);
                ShowToast(Tr($"‘{group.Name}’ 그룹을 삭제했습니다. 대화 기록은 유지됩니다", $"Deleted group ‘{group.Name}’. Chat history is kept"));
            },
        },
    };

    /// A conversation's ⋯ (or right-click): into a group or out of it, 세션 종료, delete (asked once more).
    private List<ActionItem> ThreadActions(ChatThread t, FrameworkElement? anchor)
    {
        var list = new List<ActionItem>();
        foreach (var g in host.Chats.Groups.Where(g => g.Id != t.Group))
        {
            var to = g;
            list.Add(new ActionItem { Title = Tr($"{g.Name}에 넣기", $"Move to {g.Name}"), Glyph = G.Folder, Run = () => host.Chats.MoveTo(t, to) });
        }
        list.Add(new ActionItem
        {
            Title = Tr("새 그룹을 만들어 넣기", "Move to new group"),
            Glyph = G.Add,
            Run = () =>
            {
                var g = host.Chats.NewGroup();
                host.Chats.MoveTo(t, g);
                StartRename(g);
            },
        });
        if (t.Group is not null) list.Add(new ActionItem { Title = Tr("그룹에서 빼기", "Remove from group"), Glyph = Out, Run = () => host.Chats.MoveTo(t, null) });
        if (host.Chats.Threads.Contains(t)) list.Add(new ActionItem { Title = Tr("여러 개 고르기", "Select multiple"), Glyph = G.Several, Run = () => StartSelect(t) });
        if (host.Chats.IsLive(t) || host.Chats.Threads.Contains(t)) list.Add(new ActionItem { Title = "" });
        if (host.Chats.IsLive(t)) list.Add(new ActionItem { Title = Tr("세션 종료", "End session"), Note = Tr("대화는 유지", "Chats are kept"), Glyph = G.Stop, Run = () => EndSession(t) });
        if (host.Chats.Threads.Contains(t))
            list.Add(new ActionItem
            {
                Title = Tr("대화 삭제", "Delete chat"),
                Glyph = G.Delete,
                Danger = true,
                Run = () => Dispatcher.BeginInvoke(() => menu.Open(new List<ActionItem>
                {
                    new() { Title = Tr($"‘{NameOf(t)}’ 삭제", $"Delete ‘{NameOf(t)}’"), Glyph = G.Delete, Danger = true, Run = () => host.DeleteThread(t) },
                    new() { Title = Tr("취소", "Cancel"), Glyph = G.Close },
                }, anchor)),
            });
        return list;
    }

    // ── dragging a conversation onto a group ────────────────────────────────────────────────────
    /// Over a group (its line, its conversations) → into it; anywhere else in the list → out of its group.
    private DragDropEffects DragThread(DragEventArgs e, bool drop)
    {
        ChatGroup? into = null;
        bool inList = false;
        for (var d = e.OriginalSource as DependencyObject; d is not null && !inList; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement { Tag: ChatGroup g })
            {
                into = g;
                inList = true;
            }
            else if (ReferenceEquals(d, listScroll)) inList = true;
        }
        Mark(into);
        if (!inList || draggedThread is not { } moved || (e.AllowedEffects & DragDropEffects.Move) == 0) return DragDropEffects.None;
        if (drop)
        {
            Mark(null);
            if (!host.Chats.Threads.Contains(moved)) return DragDropEffects.None;
            host.Chats.MoveTo(moved, into);
        }
        return DragDropEffects.Move;
    }

    /// The group a dragged conversation would go into, in the accent's tint.
    private void Mark(ChatGroup? group)
    {
        var header = group is null ? null : headers.GetValueOrDefault(group.Id);
        if (ReferenceEquals(header, dropMark)) return;
        if (dropMark is not null) dropMark.Target = false;
        dropMark = header;
        if (header is not null) header.Target = true;
    }

    // ── QA ──────────────────────────────────────────────────────────────────────────────────────
    public void CaptureMenuForQa(ChatThread t, string file)
    {
        menu.Open(ThreadActions(t, title), title);
        menu.Capture(file);
        menu.Close();
    }

    public void RenameForQa(ChatGroup group, bool start)
    {
        if (start) StartRename(group);
        else EndRename(group, false, "");
    }
}
