using System.Windows;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// 설정 > 일반 > 모양's 스타일: a picture of the launcher in each style (StyleTiles), on the page itself under the group's
/// title; the group's other lines start a card under them. A match while filtering is a plain line with the names.
internal sealed partial class SettingsView
{
    /// 모양's title and its first line.
    private void StyleRows(Settings s, string filter)
    {
        string title = Tr("스타일", "Style"), sub = Tr("창과 메뉴의 유리, 모서리, 고른 줄 모양을 바꿉니다. 기능은 그대로입니다.", "Changes the glass, corners, and selected rows of windows and menus. Features stay the same.");
        var options = new[]
        {
            (key: UiStyle.DefaultKey, name: Tr("기본", "Default")), (key: UiStyle.GlassKey, name: Tr("글래스", "Glass")),
        };
        string value = UiStyle.Normalize(s.UiStyle), group = Tr("모양", "Appearance");
        if (collected is not null || filter.Length > 0)
        {
            Header(group);
            Choice(title, sub, options, value, SettingEffects.UiStyle, filter);
            return;
        }
        // the pictures say what the group's first line is about, so its title and its words stand over them
        Header(group, sub, drawn: title);
        if (pageKey != current) return;
        var tiles = new StyleTiles(options, value);
        void Pick(string style)
        {
            SettingEffects.UiStyle(style);
            Settings.Save();
        }
        tiles.Picked += Pick;
        var row = Place(title, sub, () =>
        {
            var r = new Row(null, double.NaN) { Padding = new Thickness(0), Selectable = false, OwnLook = on => tiles.Lit = on };
            r.Cells.ColumnDefinitions[0].Width = new GridLength(0);
            r.Add(tiles, new GridLength(1, GridUnitType.Star));
            return r;
        }, () => Pick(tiles.Cycle()), d =>
        {
            Pick(tiles.Step(d));
            return true;
        }, filter, bare: true);
        if (row is null) return;
        row.Clicked = () => Select(row); // between the tiles nothing is picked
    }
}
