using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The launcher's 단축키 (Mode.Keys): the shortcuts given to single items, each as its item with the keys at its end. Enter
/// runs the item; 더보기 has what changes its keys or takes them off (ItemKeyActions).
internal sealed partial class Engine
{
    public List<Section> KeysView(string text)
    {
        if (ItemKeys.All.Count == 0)
            return [new Section(null)
            {
                Empty = new EmptyWords(G.Keyboard, Tr("지정된 단축키 없음", "No shortcuts assigned"),
                    Tr("런처에서 항목을 고르고 Ctrl+K로 지정하세요", "Select an item in the launcher and press Ctrl+K to assign one"), Steps:
                    new ActionItem { Title = Tr("런처에서 항목 선택", "Select item in launcher"), Glyph = G.Search, StayOpen = true, Run = () => host.Window.Go(Mode.Root) }),
            }];
        var found = ItemKeys.Matching(text);
        if (found.Count == 0) return [];
        var s = new Section(Tr("지정된 단축키", "Assigned shortcuts"), $"{found.Count}");
        s.Items.AddRange(found.Select(KeyEntry));
        return [s];
    }

    /// Its item as everywhere else, by its own id, which is what its shortcut is found by.
    private ResultItem KeyEntry(ItemKey k)
    {
        var entry = k.Item;
        var item = FromFavorite(entry);
        string? wrong = item is null ? Tr("항목을 찾지 못했습니다. 위치를 확인하거나 단축키를 다시 지정하세요.", "Item not found. Check its location or reassign the shortcut.")
            : host.Shortcuts?.Status("item:" + entry.Id) == "taken" ? Tr("다른 앱에서 사용 중인 키", "Key already in use by another app")
            : null;
        item ??= new ResultItem { Id = entry.Id, Kind = ItemKind.Command, Title = entry.Title, Icon = IconSpec.Of(G.Info), AsFavorite = entry, Run = () => host.RunItemKey(entry) };
        if (wrong is not null) (item.Subtitle, item.FolderLine) = (wrong, false);
        // a cap's own + would part the combo there (Ui\Controls\Keys.cs)
        item.AccessoryKeys = string.Join("+", Hotkeys.Parts(k.Combo).Select(key => key.Replace("+", "Plus")));
        item.PrimaryLabel = Tr("실행", "Run");
        return item;
    }
}
