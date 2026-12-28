using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Search;

namespace Bloom.Ui;

/// A switch wears its state on its seat and says it under the pointer and to a screen reader.
internal static class SwitchCard
{
    public static Panel List() => DeviceRow.Plate(new UniformGrid { Rows = 1 }, new Thickness(8, 0, 8, 0));

    public static Row Make(ResultItem item, char glyph, bool? on, string state)
    {
        var p = Theme.P;
        var seat = Icons.OnTile(Theme.Glyph(glyph, 20, on == true ? p.OnFg : p.TileOff), 48);
        seat.Background = on == true ? p.On : p.Tile;
        seat.HorizontalAlignment = HorizontalAlignment.Center;
        var name = Theme.T(item.Title, Row.HomeRest, p.Text);
        name.TextAlignment = TextAlignment.Center;
        name.Margin = new Thickness(0, 6, 0, 0);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { seat, name } };
        string says = $"{item.Title}, {state}";
        var row = new Row(item, 96) { Margin = default, Padding = default, ToolTip = says };
        AutomationProperties.SetName(row, says);
        CardRow.Fill(row, stack);
        if (on is null) row.Opacity = ButtonLook.Unusable;
        else ButtonPress.On(row);
        return row;
    }
}
