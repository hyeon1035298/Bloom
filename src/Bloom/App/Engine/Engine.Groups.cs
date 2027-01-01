using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Favorites folders: a tile in the favorites row that opens a list of the apps (and anything else
/// pinned) put in it — one set per kind of work.
internal sealed partial class Engine
{
    /// The folder's tile: its first four icons in a small grid (Data = the items, for FavStrip).
    private ResultItem FromGroup(Favorites.Entry g)
    {
        var kids = (g.Items ?? new()).Select(FromFavorite).Where(i => i is not null).Select(i => i!).ToList();
        var own = GroupIcon(g.Icon);
        var item = new ResultItem
        {
            Id = g.Id,
            Kind = ItemKind.Group,
            Title = g.Title,
            Subtitle = kids.Count == 0 ? Tr("비어 있음", "Empty") : string.Join(", ", kids.Take(3).Select(k => k.Title)) + (kids.Count > 3 ? Tr($" 외 {kids.Count - 3}개", $" and {kids.Count - 3} more") : ""),
            Accessory = Tr($"폴더, {kids.Count}개", $"Folder, {kids.Count} items"),
            Icon = own ?? IconSpec.Of(G.Folder),
            Data = own is null ? kids : null, // FavStrip draws the small icons only when the folder has no icon of its own
            PrimaryLabel = Tr("폴더 열기", "Open Folder"),
            StayOpen = true,
            Run = () => host.Window.OpenGroup(g.Id),
        };
        item.MoreActions = () => GroupActions(g);
        return item;
    }

    private List<ActionItem> GroupActions(Favorites.Entry g)
    {
        var list = new List<ActionItem>();
        list.Add(new ActionItem { Title = Tr("폴더 이름 바꾸기", "Rename folder"), Glyph = RenameGlyph, Group = ActionGroup.Item, StayOpen = true, Run = () => host.Window.StartForm(GroupForm(g, null)) });
        list.Add(new ActionItem { Title = Tr("아이콘 바꾸기…", "Change icon…"), Glyph = G.Palette, Group = ActionGroup.Item, StayOpen = true, Run = () => host.Window.PickGroupIcon(g.Id) });
        list.Add(new ActionItem
        {
            Title = Tr("폴더 풀기 (안의 항목은 즐겨찾기 줄로)", "Ungroup folder (move items to favorites bar)"),
            Glyph = G.Folder,
            Group = ActionGroup.Item,
            StayOpen = true,
            Run = () =>
            {
                Favorites.DeleteGroup(g.Id, true);
                host.Window.Go(Mode.Root);
            },
        });
        list.Add(new ActionItem
        {
            Title = Tr("폴더 삭제 (안의 항목도 즐겨찾기에서 제외됩니다)", "Delete folder (also removes items from favorites)"),
            Glyph = G.Delete,
            Danger = true,
            StayOpen = true,
            Run = () => host.Window.Confirm(Tr($"‘{g.Title}’ 폴더를 즐겨찾기에서 삭제합니다", $"Delete folder ‘{g.Title}’ from favorites?"),
                Tr($"안에 있는 항목 {g.Items?.Count ?? 0}개도 즐겨찾기에서 빠지고 앱은 그대로 남습니다.", $"Its {g.Items?.Count ?? 0} items leave favorites too, the apps stay installed."), new ActionItem
                {
                    Title = Tr("삭제", "Delete"),
                    Glyph = G.Delete,
                    Danger = true,
                    StayOpen = true,
                    Run = () =>
                    {
                        Favorites.DeleteGroup(g.Id, false);
                        host.Window.Go(Mode.Root);
                    },
                }),
        });
        return list;
    }

    /// Icons a folder can wear (Segoe Fluent): kinds of work.
    public static readonly (char glyph, string name)[] GroupGlyphs =
    {
        ('\uE714', Tr("영상", "Video")), ('\uE722', Tr("카메라", "Camera")), ('\uEB9F', Tr("사진", "Photo")), ('\uE790', Tr("색", "Color")), ('\uE70F', Tr("그리기", "Drawing")), ('\uE943', Tr("코드", "Code")),
        ('\uE7FC', Tr("게임", "Game")), ('\uE8D6', Tr("음악", "Music")), ('\uE720', Tr("마이크", "Microphone")), ('\uE8A5', Tr("문서", "Document")), ('\uE821', Tr("작업", "Work")), ('\uE77B', Tr("사람", "People")),
        ('\uE774', Tr("웹", "Web")), ('\uE8BD', Tr("대화", "Chat")), ('\uE734', Tr("별", "Star")), ('\uEB51', Tr("하트", "Heart")),
    };

    // The entry owns its path string. Replacing it drops the probe with it, even while an old drive wakes.
    private readonly ConditionalWeakTable<string, BackgroundSnapshot<string?>> groupIcons = new();

    /// A folder's own icon: "glyph:E714" → that glyph; a picture → its thumbnail; a program or .ico → its icon.
    /// Until the file is found the folder shows its usual fallback, as it does for a missing file.
    private IconSpec? GroupIcon(string? icon)
    {
        if (string.IsNullOrEmpty(icon)) return null;
        if (icon.StartsWith("glyph:", StringComparison.Ordinal) && int.TryParse(icon[6..], System.Globalization.NumberStyles.HexNumber, null, out int code))
            return IconSpec.Of((char)code);
        if (groupIcons.GetValue(icon, Probe).Read() is null) return null;
        return Search.Detail.IsPicture(icon) ? IconSpec.Thumb(icon) : IconSpec.Shell(icon);

        BackgroundSnapshot<string?> Probe(string path)
        {
            // Returning the same reference on later checks avoids another redraw for an unchanged file.
            var probe = new BackgroundSnapshot<string?>(null, () => System.IO.File.Exists(path) ? path : null, 5000, "favorite icon");
            probe.Updated += () => host.Window?.Dispatcher.BeginInvoke(host.Window.DataChanged);
            return probe;
        }
    }

    /// The folder's list: its items with their own actions plus the folder's.
    public List<Section> GroupView(string groupId, string text)
    {
        var sections = new List<Section>();
        if (Favorites.Group(groupId) is not { } g)
        {
            var gone = new Section(null);
            gone.Empty = new(G.Folder, Tr("폴더 없음", "No folders"));
            sections.Add(gone);
            return sections;
        }
        var q = new Query(text);
        var kids = new List<ResultItem>();
        foreach (var e in g.Items ?? new())
        {
            if (FromFavorite(e) is not { } item) continue;
            if (!q.IsEmpty && Matcher.Score(q, new MatchTarget(item.Title, item.Subtitle is null ? null : new[] { item.Subtitle })) <= 0) continue;
            var more = item.MoreActions;
            string id = e.Id;
            item.MoreActions = () =>
            {
                var list = more?.Invoke() ?? new List<ActionItem>();
                list.Add(new ActionItem { Title = Tr("위로", "Move Up"), Keys = "Ctrl+Shift+Up", Glyph = G.Up, StayOpen = true, Run = () => { Favorites.MoveInGroup(groupId, id, -1); host.Window.Refresh(true); } });
                list.Add(new ActionItem { Title = Tr("아래로", "Move Down"), Keys = "Ctrl+Shift+Down", Glyph = G.Down, StayOpen = true, Run = () => { Favorites.MoveInGroup(groupId, id, 1); host.Window.Refresh(true); } });
                list.Add(new ActionItem { Title = Tr("즐겨찾기 줄로 꺼내기", "Move out to favorites bar"), Glyph = G.Up, StayOpen = true, Run = () => { Favorites.TakeOut(groupId, id); host.Window.Refresh(false); } });
                list.Add(new ActionItem { Title = Tr("이 폴더에서 빼기", "Remove from this folder"), Keys = "Ctrl+Delete", Glyph = G.Delete, Group = ActionGroup.Away, StayOpen = true, Run = () => { var back = Favorites.Remove(id); host.Window.Refresh(false); host.Window.ShowUndo(Tr("즐겨찾기에서 제거 완료", "Removed from Favorites"), back); } });
                return list;
            };
            kids.Add(item);
        }
        var s = new Section(g.Title, Tr($"{(g.Items?.Count ?? 0)}개", $"{(g.Items?.Count ?? 0)}"));
        foreach (var k in kids) s.Items.Add(k);
        if (kids.Count == 0)
            s.Empty = new(G.Folder, q.IsEmpty ? Tr("비어 있음", "Empty") : Tr("검색 결과 없음", "No results found"),
                Tr("앱을 검색하고 Ctrl+K → ‘즐겨찾기 폴더에 넣기’를 선택하세요.", "Search for an app, press Ctrl+K, and select 'Add to favorites folder'."),
                Steps: [new() { Title = Tr("더보기", "More"), Keys = "Ctrl+K", StayOpen = true, Run = () => host.Window.Choose(g.Title, GroupActions(g)) }]);
        sections.Add(s);
        return sections;
    }

    /// Name a new folder (with `first` in it), or rename one.
    public FormSpec GroupForm(Favorites.Entry? existing, Favorites.Entry? first)
    {
        var f = new FormSpec { Title = existing is null ? Tr("새 즐겨찾기 폴더", "New favorites folder") : Tr("폴더 이름 바꾸기", "Rename folder"), Back = existing is null ? Mode.Root : Mode.Group };
        f.Fields.Add(new FormField
        {
            Label = Tr("이름", "Name"),
            Hint = Tr("예) 영상 편집", "e.g. Video Editing"),
            Value = existing?.Title ?? "",
            Check = v => v.Trim().Length > 0 ? (v.Trim(), null) : (null, Tr("이름을 입력하세요", "Enter a name")),
        });
        f.Done = form =>
        {
            if (existing is not null)
            {
                Favorites.RenameGroup(existing.Id, form[0]);
                host.Window.OpenGroup(existing.Id);
                return;
            }
            var g = Favorites.AddGroup(form[0]);
            if (first is not null) Favorites.AddToGroup(g.Id, first);
            host.Window.Go(Mode.Root);
            host.Window.ShowToast(Tr($"‘{g.Title}’ 폴더 생성 완료", $"Created folder '{g.Title}'"));
        };
        return f;
    }

    public ResultItem NewGroupItem() => new()
    {
        Id = "group:new",
        Kind = ItemKind.Command,
        Title = Tr("즐겨찾기 폴더 만들기", "Create favorites folder"),
        Subtitle = Tr("작업별로 앱을 묶어 두는 폴더", "Folder for grouping apps by workflow or task"),
        Accessory = Tr("명령", "Command"),
        Icon = IconSpec.Of(G.Folder),
        PrimaryLabel = Tr("만들기", "Create"),
        StayOpen = true,
        Run = () => host.Window.StartForm(GroupForm(null, null)),
    };
}
