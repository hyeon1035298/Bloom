using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// What can be done to a result: its actions panel, confirmations, pickers, favorites.
internal sealed partial class Launcher
{
    /// A press outside the open panel closes it and does nothing more, as at the popup menus; only the right button's
    /// release still opens the menu of what it is on.
    private void WireActions()
    {
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!actions.IsOpen || actions.IsMouseOver) return;
            actions.Close();
            swallowUp = e.Handled = true;
        };
        PreviewMouseRightButtonDown += (_, _) =>
        {
            if (!actions.IsMouseOver) actions.Close();
        };
    }

    public void RunAction(ActionItem a)
    {
        actions.Close();
        if (!a.StayOpen) Dismiss();
        try
        {
            a.Run();
        }
        catch (Exception e)
        {
            Log.Error("action " + a.Title, e);
        }
        if (a.StayOpen && IsShowing && !actions.IsOpen && OpenPicker == PickerKind.None) FocusBox();
    }

    /// A second Enter must never confirm a destructive action, nor one that takes a file away (`careful`).
    public void Confirm(string question, string? note, ActionItem yes, bool careful = false)
    {
        var cancel = new ActionItem { Title = Tr("취소", "Cancel"), StayOpen = true };
        if (yes.Danger || careful) actions.Ask(question, note, yes, cancel);
        else actions.Ask(question, note, cancel, yes);
    }

    /// A few choices in the action panel, on the selected row (컬러 팔레트's 전체 복사) or under `near`, the control that
    /// opened them (its 색 순서), with the one at `select` chosen first: Enter runs one, Esc closes it.
    public void Choose(string title, List<ActionItem> list, FrameworkElement? near = null, int select = 0)
    {
        if (panel is { IsActive: true }) Unattended.Activate(this); // the keyboard goes where the choices are
        actions.Open(title, list, select, near is not null && BoxOf(near) is { } box ? box : SelectedBox());
    }

    /// 명령 고르기: commands ticked on or off, `lines` as they are now. Each press runs its line and `reopen`s the list at
    /// it, drawn from what that changed.
    private void TickCommands(IEnumerable<ActionItem> lines, FrameworkElement? near, int at, Action<int> reopen)
    {
        var list = lines.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            var (line, turn, place) = (list[i], list[i].Run, i);
            line.StayOpen = true;
            line.Run = () =>
            {
                turn();
                reopen(place);
            };
        }
        Choose(Tr("명령 고르기", "Choose Commands"), list, near, at);
    }

    public List<ActionItem> ActionsFor(ResultItem item)
    {
        var list = new List<ActionItem>();
        if (item.Run is not null && item.PrimaryLabel.Length > 0)
            list.Add(new ActionItem { Title = item.PrimaryLabel, Keys = "Enter", Glyph = MainGlyph(item), Run = item.Run, StayOpen = item.StayOpen });
        if (item.MoreActions?.Invoke() is { } more) list.AddRange(more);
        if (item.Pinnable)
        {
            bool fav = Favorites.Has(item.Id);
            list.Add(new ActionItem
            {
                Title = fav ? Tr("즐겨찾기에서 빼기", "Remove from Favorites") : Tr("즐겨찾기에 추가", "Add to Favorites"),
                Keys = "Ctrl+D",
                Glyph = fav ? G.Unstar : G.Star,
                Group = ActionGroup.Bloom,
                StayOpen = true,
                Run = () => ToggleFavorite(item),
            });
            // the menu keeps what is about the item itself (a longer one was cut off at its end): a favorite
            // moves with Ctrl+Shift+←→ or a drag in the row, and AI drawing and the original icon sit in 아이콘 바꾸기
            if (fav)
                list.Add(new ActionItem { Title = Tr("아이콘 바꾸기…", "Change icon…"), Glyph = G.Palette, Group = ActionGroup.Bloom, StayOpen = true, Run = () => PickPicture(item.Id, item.Title) });
            list.Add(new ActionItem { Title = Tr("즐겨찾기 폴더에 넣기…", "Add to Favorites folder…"), Glyph = G.Folder, Group = ActionGroup.Bloom, StayOpen = true, Run = () => PickGroup(item) });
            list.AddRange(Engine.ItemKeyActions(item));
            if (Home.ForCommand(item.Id) is { } widget)
            {
                bool on = Home.IsOn(widget);
                list.Add(new ActionItem { Title = on ? Tr($"홈에서 빼기 ({Home.Name(widget)})", $"Remove from Home ({Home.Name(widget)})") : Tr($"홈에 고정 ({Home.Name(widget)})", $"Pin to Home ({Home.Name(widget)})"), Glyph = G.Pin, Group = ActionGroup.Bloom, StayOpen = true, Run = () => { Home.Set(widget, !on); ShowToast(on ? Tr($"홈에서 ‘{Home.Name(widget)}’ 제거 완료", $"Removed ‘{Home.Name(widget)}’ from Home") : Tr($"홈에 ‘{Home.Name(widget)}’ 고정 완료", $"Pinned ‘{Home.Name(widget)}’ to Home")); Refresh(true); } });
            }
            if (Usage.Current.Items.ContainsKey(item.Id) && Mode == Mode.Root && box.Text.Length == 0 && !fav)
            {
                bool often = inStrip && strip!.KeyOf(stripSel) == Home.MostUsedKey;
                list.Add(new ActionItem { Title = often ? Tr("자주 여는 앱에서 빼기", "Remove from Most Opened Apps") : Tr("최근 사용에서 빼기", "Remove from Recent"), Glyph = G.Delete, Group = ActionGroup.Bloom, StayOpen = true, Run = () => { Usage.Forget(item.Id); Refresh(false); } });
            }
        }
        if (Mode == Mode.Root && HiddenResults.CanHide(item) && !(box.Text.Length == 0 && Favorites.Has(item.Id))) // a favorite stays on the home
            list.Add(new ActionItem { Title = Tr("검색에서 숨기기", "Hide from search"), Glyph = G.Hide, Group = ActionGroup.Bloom, StayOpen = true, Run = () => HideResult(item) });
        return list;
    }

    /// The symbol of the menu's first line, what Enter does: its own where it was given one, else the item's.
    private static char MainGlyph(ResultItem item) =>
        item.PrimaryGlyph != '\0' ? item.PrimaryGlyph : item.Icon.Glyph != '\0' ? item.Icon.Glyph : G.NewWindow;

    /// Ctrl+K › 검색에서 숨기기: the row leaves the search and the home's suggestions until 설정 › 런처 › 숨긴 항목 brings it back.
    private void HideResult(ResultItem item)
    {
        HiddenResults.Add(item);
        ShowToast(Tr($"‘{ClipText(item.Title, 16)}’을(를) 숨겼습니다. 설정 › 런처 › 숨긴 항목에서 되돌릴 수 있습니다", $"Hidden ‘{ClipText(item.Title, 16)}’. Restore in Settings › Launcher › Hidden items"));
        Refresh(false);
    }

    /// The symbols a favorite (or folder) can wear on its black tile; ticked = the one it has.
    public void PickPicture(string id, string title)
    {
        string? now = Favorites.Find(id)?.Mono;
        var list = Icons.Pictures.Select(p => new ActionItem
        {
            Title = p.name,
            Glyph = p.value == "pic:sparkle" ? G.Sparkle : (char)int.Parse(p.value.AsSpan(4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture),
            On = p.value == now,
            StayOpen = true,
            Run = () =>
            {
                Favorites.SetMono(id, p.value);
                Refresh(true);
            },
        }).ToList();
        list.Insert(0, new ActionItem { Title = Tr("AI로 그리기… (원하는 그림을 말로)", "Generate with AI… (describe the icon)"), Glyph = G.Sparkle, StayOpen = true, Run = () => StartForm(Engine.AiIconForm(id, title)) });
        if (now is not null) list.Add(new ActionItem { Title = Tr("원래 아이콘으로", "Reset to original icon"), Glyph = G.Refresh, StayOpen = true, Run = () => { Favorites.SetMono(id, null); Refresh(true); } });
        actions.Open(Tr($"‘{ClipText(title, 16)}’ 그림 아이콘", $"Graphic icon for ‘{ClipText(title, 16)}’"), list, Math.Max(0, Array.FindIndex(Icons.Pictures, p => p.value == now) + 1));
    }

    /// AI draws a favorite's icon (one Claude call); the toast says when it starts and how it ended.
    public async void DrawIcon(string id, string name, string? idea)
    {
        ShowToast(Tr($"‘{ClipText(name, 14)}’ 아이콘 생성 중… (사용량 1회)", $"Generating icon for ‘{ClipText(name, 14)}’… (uses 1 request)"));
        var (icon, error) = await Ai.IconMaker.Draw(name, idea, System.Threading.CancellationToken.None);
        if (icon is null)
        {
            ShowToast(error ?? Tr("아이콘을 만들지 못했습니다. 다시 시도하세요", "Could not generate icon. Try again"));
            return;
        }
        Favorites.SetMono(id, icon);
        if (IsShowing && Mode == Mode.Root) Refresh(true);
        ShowToast(Tr($"‘{ClipText(name, 14)}’ 아이콘을 바꿨습니다. Ctrl+K로 다시 그릴 수 있습니다", $"‘{ClipText(name, 14)}’ icon updated. Press Ctrl+K to redraw"));
    }

    /// Which folder an item goes into (or a new one).
    private void PickGroup(ResultItem item)
    {
        if (item.AsFavorite is not { } entry) return;
        var groups = Favorites.Current.Items.Where(g => g.Kind == Favorites.GroupKind).ToList();
        string? now = Favorites.GroupOf(item.Id)?.Id;
        var list = groups.Select(g => new ActionItem
        {
            Title = g.Title,
            Note = Tr($"{g.Items?.Count ?? 0}개", $"{g.Items?.Count ?? 0}"),
            Glyph = G.Folder,
            On = g.Id == now,
            StayOpen = true,
            Run = () =>
            {
                Favorites.AddToGroup(g.Id, entry);
                ShowToast(Tr($"‘{g.Title}’에 추가 완료", $"Added to ‘{g.Title}’"));
                Refresh(true);
            },
        }).ToList();
        list.Add(new ActionItem { Title = Tr("새 폴더 만들기…", "New Folder…"), Glyph = G.Add, StayOpen = true, Run = () => StartForm(Engine.GroupForm(null, entry)) });
        actions.Open(Tr($"즐겨찾기 폴더에 넣기, {ClipText(item.Title, 20)}", $"Add to favorites folder, {ClipText(item.Title, 20)}"), list);
    }

    private void ToggleFavorite(ResultItem item)
    {
        if (item.AsFavorite is not { } e) return;
        if (Favorites.Has(item.Id))
        {
            Favorites.Remove(item.Id);
            ShowToast(Tr("즐겨찾기에서 제거 완료", "Removed from Favorites"));
        }
        else
        {
            Favorites.Add(e);
            ShowToast(Tr("즐겨찾기 추가 완료", "Added to Favorites"));
        }
        Refresh(true);
    }

    private void MoveFavorite(ResultItem item, int delta)
    {
        if (Mode == Mode.Group && groupId is not null) Favorites.MoveInGroup(groupId, item.Id, delta);
        else if (Favorites.Current.Items.Exists(e => e.Id == item.Id)) Favorites.Move(item.Id, delta); // the row: items and folders
        else return;
        Refresh(true);
    }

    public void OpenActions()
    {
        if (Mode == Mode.Chat)
        {
            var items = chat.Actions(thread);
            items.Insert(Math.Min(4, items.Count), new ActionItem { Title = Tr("AI 채팅 창에서 열기", "Open in AI Chat Window"), Keys = "Ctrl+Shift+O", Glyph = G.NewWindow, Run = OpenInWindow });
            items.Insert(5, new ActionItem { Title = Pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top"), Keys = "Ctrl+P", Glyph = Pinned ? '\uE77A' : '\uE718', StayOpen = true, Run = () => SetPinned(!Pinned) });
            // the folder chip takes no keyboard focus: this list is the way to it by keys
            if (thread is not null && Ai.T3Chats.IsDraft(thread) && FolderWords() is not null)
                items.Insert(6, new ActionItem { Title = Tr("T3에서 작업할 폴더", "Folder to work in with T3"), Glyph = G.Folder, StayOpen = true, Run = PickFolder });
            actions.Open(Tr("AI 채팅", "AI Chat"), items);
            return;
        }
        if (Selected is { } item) OpenActions(item, SelectedBox());
        else if (emptyWords?.Steps is [{ Keys: "Ctrl+K" } step, ..]) RunAction(step);
    }

    /// A small choice of its own in the action panel (Bloom Lens' 실험실로 보내기: which experiment).
    public void OpenChoices(string title, List<ActionItem> choices) => actions.Open(title, choices, 0, SelectedBox());

    public void OpenActions(ResultItem item) => OpenActions(item, null);

    /// What can be done to `item`, on `near`; away from it the menu says whose it is. What a second key does as well stands
    /// once, with the first.
    private void OpenActions(ResultItem item, Rect? near)
    {
        var list = ActionsFor(item).DistinctBy(a => a.Title).ToList();
        if (list.Count > 0) actions.Open(near is null ? item.Title : "", list, 0, near);
    }

    /// The selected row's box in the body (the 더보기 menu opens on it); null when it isn't a list row.
    private Rect? SelectedBox() =>
        rows.Find(r => r.Selected) is { } row ? BoxOf(row)
        : gridAt < grids.Count && grids[gridAt].CellAt(cellAt) is { } cell ? BoxOf(cell) : null;

    /// `el`'s box in the body; null when it isn't shown there.
    private Rect? BoxOf(FrameworkElement el)
    {
        if (!el.IsVisible || el.ActualHeight <= 0) return null;
        try
        {
            // The file-kind arrow lives above the body, in the search line. Place its menu at the body's top.
            var bounds = el.TransformToVisual(body).TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            if (bounds.Bottom < 0) bounds.Offset(0, -bounds.Bottom);
            return bounds;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private bool boxOnReturn; // the panel closed as the keyboard went elsewhere: the search line has it once it is back

    /// The panel has closed: the search line takes the keyboard, or with the launcher no longer in front waits for it (it
    /// would take it back from the window that has it now).
    public void ActionsClosed()
    {
        if (IsActive) FocusBox();
        else boxOnReturn = true;
    }

    public void CloseActionsForQa() => actions.Close();

    /// QA (popup-perf): a key as the open panel takes it.
    public bool ActionKeyForQa(System.Windows.Input.Key key) => actions.HandleKey(key);
}
