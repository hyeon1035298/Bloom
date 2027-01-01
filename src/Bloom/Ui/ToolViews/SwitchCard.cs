using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The system view's switches: a line each on one sheet, under one another beside the mixer and in two columns where the
/// sheet has the whole width. The whole line is pressed, and says its state under the pointer and to a screen reader.
internal static class SwitchCard
{
    /// The least a column of them is wide.
    private const double Least = 240;

    /// The most of a line that why a switch is not there takes.
    private const double WhyMost = 120;

    public static Panel List() => DeviceRow.Plate(new RuledRows(DeviceRow.LineIn, most: 2, least: Least), new Thickness(SystemLines.Pad));

    /// `on` null: it cannot be switched now, and `state` says why at the end of the line.
    public static Row Make(ResultItem item, char glyph, bool? on, string state)
    {
        string says = $"{item.Title}, {state}";
        var row = new Row(item, SystemLines.LowRow)
        {
            Margin = default,
            Padding = new Thickness(0, 0, SystemLines.EndGap, 0),
            ToolTip = says,
            HeightIn = list => SystemDensity.At(list).Switch,
        };
        AutomationProperties.SetName(row, says);
        CardRow.Fill(row, new SheetName(glyph, item.Title, lit: on == true, off: on is null));
        FrameworkElement end;
        if (on is { } value)
        {
            end = Turning(item.Id, value);
            JustPressed.Watch(row, item.Id, value);
        }
        else
        {
            end = Theme.T(state, TextSize.Small, Theme.P.TextFaint);
            end.MaxWidth = WhyMost;
        }
        end.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        row.Add(end, GridLength.Auto);
        return row;
    }

    /// A switch at `value`, which goes there from the other side where a press has just turned it.
    private static Switch Turning(string id, bool value)
    {
        if (!JustPressed.Turned(id, value)) return new Switch(value);
        var turning = new Switch(!value);
        turning.Loaded += (_, _) => turning.On = value;
        return turning;
    }
}
