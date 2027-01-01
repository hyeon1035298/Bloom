using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The timer view's lists: what waits, and the examples to type. Their rows lie on one sheet with a hairline between each,
/// and say when on the sheet's middle, whatever the names before it are.
internal static class TimerRow
{
    private const double High = 44, LowHigh = 36;

    /// From the sheet's sides to the hairline between two rows.
    private const double LineIn = 14;

    /// Between a row's plane and the sheet's edge or a hairline.
    private static readonly Thickness Round = new(3, 2, 3, 2);

    /// The icon's room before the name, and the icon.
    private const double IconRoom = 40, IconSize = 15;

    /// The arrow's room at the end, the part of it that takes a press, and the arrow.
    private const double EndRoom = 34, Press = 28, Arrow = 11;

    private const double Gap = 12;

    /// The sheet's own panel, which the rows go into; its Parent is the sheet.
    public static Panel Sheet()
    {
        var rows = new RuledRows(LineIn);
        CardRow.Outline(new SmoothBorder { Child = rows, Role = () => Radii.Pane, Background = Theme.P.Pane });
        return rows;
    }

    /// The icon, the name, when it is, how far off that is (item.Live) and, with `open`, an arrow that opens its day in the
    /// calendar.
    public static Row Make(ResultItem item, bool small, Action? open = null)
    {
        var row = new Row(item, small ? LowHigh : High) { Margin = Round, Padding = default, ToolTip = item.Tip };

        var icon = Theme.Glyph(item.Icon.Glyph, IconSize, Theme.P.TextFaint);
        var mark = new Border { Width = IconRoom, Child = icon };
        DockPanel.SetDock(mark, Dock.Left);
        var name = Theme.Label(Hangul.KeepAll(item.Title), TextSize.Note, Theme.P.Text, Theme.Medium, ellipsis: true);
        name.Margin = new Thickness(0, 0, Gap, 0);

        var end = End(row, open);
        DockPanel.SetDock(end, Dock.Right);
        var away = Theme.Label(item.Live?.Invoke() ?? "", TextSize.Small, Theme.P.TextFaint);
        away.Margin = new Thickness(Gap, 0, 1, 0);
        Typography.SetNumeralAlignment(away, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(away, Dock.Right);
        var when = Theme.Label(Hangul.KeepAll(item.Subtitle ?? ""), TextSize.Aside, Theme.P.TextDim, ellipsis: true);

        var halves = new Grid();
        halves.ColumnDefinitions.Add(new ColumnDefinition());
        halves.ColumnDefinitions.Add(new ColumnDefinition());
        var first = new DockPanel { Children = { mark, name } };
        var second = new DockPanel { Children = { end, away, when } };
        Grid.SetColumn(second, 1);
        halves.Children.Add(first);
        halves.Children.Add(second);
        CardRow.Fill(row, halves);

        if (item.Live is not null) row.Tick = () => away.Text = row.Item?.Live?.Invoke() ?? away.Text;
        return row;
    }

    /// The row's end keeps its room without an arrow too, so the times over one another end on one line. While Alt is held the
    /// digit that runs the row comes there.
    private static Grid End(Row row, Action? open)
    {
        var end = new Grid { Width = EndRoom };
        if (open is not null)
        {
            string says = Tr("캘린더", "Calendar");
            var arrow = Theme.Glyph(G.Right, Arrow, Theme.P.TextFaint);
            var button = new InvokeBorder(open)
            {
                Child = arrow,
                Width = Press,
                Height = Press,
                Role = () => Radii.Control(Press),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = says,
            };
            AutomationProperties.SetName(button, says);
            button.TakePointer(plane: true);
            end.Children.Add(button);
            row.CapOver = button;
        }
        row.CapPlace = TimerCards.DigitPlace(EndRoom / 2);
        end.Children.Add(row.CapPlace);
        return end;
    }
}
