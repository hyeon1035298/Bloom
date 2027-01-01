using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Appearance keeps the live style samples in the choice. The filter uses the plain names.
internal sealed partial class SettingsView
{
    /// The page's first group's title and its first line.
    private void StyleRows(Settings s, string filter)
    {
        string title = Tr("스타일", "Style");
        var sub = Unsaid(Tr("Bloom 모양을 바꿉니다. 리퀴드 글래스는 차트와 글자를 한 바탕에 담고 버튼을 앞으로 띄웁니다.", "Change how Bloom looks. Liquid Glass puts charts and text on one surface and brings controls forward."));
        var options = new[]
        {
            (key: UiStyle.DefaultKey, name: Tr("기본", "Default")), (key: UiStyle.GlassKey, name: Tr("글래스", "Glass")),
            (key: UiStyle.LiquidKey, name: Tr("리퀴드 글래스", "Liquid Glass")),
        };
        string value = UiStyle.Normalize(s.UiStyle);
        Header(ThemeLook);
        if (collected is not null || filter.Length > 0)
        {
            Choice(title, sub, options, value, SettingEffects.UiStyle, filter);
            return;
        }
        if (pageKey != current) return;
        var tiles = new StyleTiles(options, value);
        var pick = Kept<string>(title, value, SettingEffects.UiStyle);
        tiles.Picked += pick;
        var row = Place(title, sub, () => Line(title, null, tiles), () => pick(tiles.Cycle()), d =>
        {
            pick(tiles.Step(d));
            return true;
        }, filter);
        if (row is null) return;
        row.Clicked = () => Select(row);
        row.OwnLook = on => tiles.Lit = on;
    }
}
