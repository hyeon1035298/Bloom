using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The system view's two lists. Each shares one card, and the same glyph and name as the system window.
internal static class DeviceRow
{
    public static Panel List() => Plate(new StackPanel(), new Thickness(SystemLines.Pad));

    public static Panel Plate(Panel rows, Thickness pad)
    {
        _ = new SmoothBorder
        {
            Child = rows,
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = pad,
            Role = () => Radii.Raised,
            Background = Theme.P.Pane,
        };
        return rows;
    }

    public static Row Make(ResultItem item, char glyph, bool current, double height = SystemLines.LowRow)
    {
        var row = new Row(item, height) { Margin = default, Padding = new Thickness(0, 0, SystemLines.EndGap, 0), ToolTip = item.Title };
        var name = new GlyphName();
        name.Show(glyph, item.Title, current);
        CardRow.Fill(row, name);
        if (current)
        {
            var check = Theme.Glyph(G.Check, TextSize.Row, Theme.P.Text);
            check.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
            row.Add(check, GridLength.Auto);
        }
        ButtonPress.On(row);
        return row;
    }

    private static readonly string[] HeadphoneWords = ["headphone", "headset", "earphone", "earbud", "buds", "airpods", "헤드폰", "헤드셋", "이어폰"];
    private static readonly string[] ScreenWords = ["hdmi", "displayport", "display audio", "monitor", "nvidia", "모니터", "tv"];
    private static readonly string[] SpeakerWords = ["speaker", "스피커"];

    /// The icon its name suggests; a plain device when it suggests none.
    public static char Glyph(string name)
    {
        bool Says(string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Says(HeadphoneWords) ? '\uE7F6' : Says(ScreenWords) ? G.Screen : Says(SpeakerWords) ? '\uE7F5' : '\uE772';
    }
}
