using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Bloom.Ui;

/// Where the parts of the timer view stand (Section.Place): one column, in the middle of a launcher that is wider than it,
/// each part under a heading that starts on the edge of its cards.
internal static class TimerPlace
{
    /// The column's width where there is room for it.
    public const double Widest = 696;

    /// A heading's line, and the room over the first one and over the others, and under each. The short launcher's (`small`)
    /// are lower, so that three waiting ones still fit without scrolling.
    private const double Line = 18, LowLine = 16;
    private const double FirstAbove = 5, Above = 24, FirstBelow = 17, Below = 13, LowAbove = 13, LowBelow = 8;

    /// Over the first card where it has no heading.
    private const double BareAbove = 9;

    /// A part with no heading: the short launcher's countdown, which says itself what it is.
    public static Func<Panel, Panel> Bare() => list =>
    {
        var column = Column(list);
        column.Margin = column.Margin with { Top = BareAbove };
        return column;
    };

    /// A part under its heading, `first` where it is the view's first. `count`: how many there are, after the title.
    /// `rows`: makes the panel its rows go into; null: one under another in the column.
    public static Func<Panel, Panel> Under(string title, bool small, bool first = false, int? count = null, Func<Panel>? rows = null) => list =>
    {
        var column = Column(list);
        column.Children.Add(Heading(title, count, small, first));
        if (rows is null) return column;
        var panel = rows();
        column.Children.Add(panel.Parent as FrameworkElement ?? panel);
        return panel;
    };

    /// Cards in `across` equal columns, `gap` apart, those at the ends on the column's edges. Each card keeps half of the gap
    /// at both its sides.
    public static Func<Panel> Cards(int across, double gap) => () => new UniformGrid { Columns = across, Margin = new Thickness(-gap / 2, 0, -gap / 2, 0) };

    /// Its words are drawn at their own widths and in grey, as the large digits are, not on the launcher's pixel grid.
    private static StackPanel Column(Panel list)
    {
        var column = new StackPanel { MaxWidth = Widest, Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0) };
        TextOptions.SetTextFormattingMode(column, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(column, TextRenderingMode.Grayscale);
        list.Children.Add(column);
        return column;
    }

    private static StackPanel Heading(string title, int? count, bool small, bool first)
    {
        var name = Theme.T(title, small ? TextSize.Small : TextSize.Row, small ? Theme.P.TextDim : Theme.P.Text, Theme.Medium);
        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Height = small ? LowLine : Line,
            Margin = new Thickness(0, first ? FirstAbove : small ? LowAbove : Above, 0, small ? LowBelow : first ? FirstBelow : Below),
            Children = { name },
        };
        if (count is { } many)
        {
            var number = Theme.T(many.ToString(CultureInfo.InvariantCulture), TextSize.Small, Theme.P.TextFaint);
            number.Margin = new Thickness(8, small ? 0 : 1, 0, 0); // on the line of the larger title
            heading.Children.Add(number);
        }
        return heading;
    }
}
