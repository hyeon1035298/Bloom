using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The rows of the system view's devices and actions, and the sheets they and the switches lie on.
internal static class DeviceRow
{
    /// From the rows' sides to the hairline between two.
    public const double LineIn = 11;

    private const double ArrowSize = 10;

    /// A sheet of rows under one another, a hairline between two.
    public static Panel List() => Plate(new RuledRows(LineIn), new Thickness(SystemLines.Pad));

    /// The sheet of the output devices.
    public static Panel Devices() => Plate(new DeviceGrid(), new Thickness(SystemLines.Pad));

    public static Panel Plate(Panel rows, Thickness pad)
    {
        CardRow.Outline(new SmoothBorder
        {
            Child = rows,
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = pad,
            Role = () => Radii.Raised,
            Background = Theme.P.Pane,
        });
        return rows;
    }

    /// `current`: it is the one in use, on a plane of its own with a check at its end.
    public static Row Make(ResultItem item, char glyph, bool current, double height = SystemLines.LowRow)
    {
        var row = new Row(item, height)
        {
            Margin = default,
            Padding = new Thickness(0, 0, SystemLines.EndGap, 0),
            ToolTip = item.Title,
            HeightIn = list => SystemDensity.At(list).Device,
        };
        CardRow.Fill(row, new SheetName(glyph, item.Title, lit: current, strong: current));
        if (current)
        {
            var check = Theme.Glyph(G.Check, TextSize.Row, Theme.P.Text);
            check.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
            row.Add(check, GridLength.Auto);
            row.Rest = Theme.P.Hover; // a step under the chosen row's plane, which the keyboard can take elsewhere
            row.Background = row.Rest;
            if (JustPressed.Turned(item.Id, true)) FadeIn(check);
        }
        JustPressed.Watch(row, item.Id, current);
        ButtonPress.On(row);
        return row;
    }

    /// An action (CommandCard), with an arrow at its end where nothing else is said there.
    public static Row Action(ResultItem item, char glyph, Func<Task<long?>>? size)
    {
        var row = CommandCard.Make(item, glyph, size);
        row.HeightIn = list => SystemDensity.At(list).Action;
        if (size is not null) return row;
        var arrow = Theme.Glyph(G.Right, ArrowSize, Theme.P.TextFaint);
        arrow.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        row.Add(arrow, GridLength.Auto);
        return row;
    }

    private static void FadeIn(FrameworkElement mark) => mark.Loaded += (_, _) =>
        new MotionTrack().Play(mark, ControlMotion.FillMs, t => mark.Opacity = ControlMotion.Fill(t), () => mark.Opacity = 1, fade: true);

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
