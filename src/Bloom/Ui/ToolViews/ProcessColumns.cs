using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The column ends are the same on every line, including the selected one: its Enter key stays in the footer.
internal static class ProcessColumns
{
    private const double Cpu = 72, Memory = 84;

    public static FrameworkElement Head(bool memory, Action<bool> sort)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Heading("CPU", Tr("CPU 순으로 보기", "Sort by CPU"), Cpu, !memory, () => sort(false)));
        row.Children.Add(Heading(Tr("메모리", "Memory"), Tr("메모리 순으로 보기", "Sort by memory"), Memory, memory, () => sort(true)));
        return row;
    }

    private static InvokeBorder Heading(string title, string tip, double width, bool selected, Action sort)
    {
        var ink = selected ? Theme.P.Text : Theme.P.TextFaint;
        var words = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (selected)
        {
            var arrow = Theme.Glyph(G.Down, TextSize.Least, ink);
            arrow.Margin = new Thickness(0, 1, 5, 0);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            words.Children.Add(arrow);
        }
        words.Children.Add(Theme.T(title, TextSize.Small, ink, selected ? Theme.Semi : Theme.Regular));
        var button = new InvokeBorder(sort)
        {
            Child = words,
            Width = width,
            Height = LauncherSpace.ChipHeight,
            CornerRadius = Radii.Control(LauncherSpace.ChipHeight),
            ToolTip = tip,
            IsOn = () => selected,
        };
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        return button;
    }

    public static Row Line(ResultItem item, string cpu, string memory)
    {
        var row = new Row(item, Row.ListHeight)
        {
            Margin = new Thickness(LauncherSpace.RowEdge, 0, LauncherSpace.RowEdge, 0),
            Padding = new Thickness(0, 0, LauncherSpace.RowPad, 0),
            Opacity = item.Run is null ? 0.6 : 1,
        };
        row.Cells.ColumnDefinitions[0].Width = new GridLength(LauncherSpace.RowPad);
        row.AddIcon(item.Icon, Icons.RowTile);
        var title = Theme.T(item.Title, TextSize.Row, Theme.P.Text);
        if (item.Subtitle is { Length: > 0 } more)
            title.Inlines.Add(new Run("   " + more) { FontSize = TextSize.Small, Foreground = Theme.P.TextFaint });
        row.Add(title, new GridLength(1, GridUnitType.Star));
        row.Add(Value(cpu), new GridLength(Cpu));
        row.Add(Value(memory), new GridLength(Memory));
        AutomationProperties.SetName(row, $"{item.Title}, {item.Subtitle}, CPU {cpu}, {Tr("메모리", "Memory")} {memory}");
        return row;
    }

    private static TextBlock Value(string text)
    {
        var value = Theme.T(text, TextSize.Small, Theme.P.TextDim);
        value.TextAlignment = TextAlignment.Right;
        Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        return value;
    }
}
