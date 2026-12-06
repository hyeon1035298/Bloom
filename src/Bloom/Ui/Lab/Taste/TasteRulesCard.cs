using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// 규칙: the canvas's Feels line, its numbered Rules and its Avoid line, as the AI wrote them (English, as the canvas is).
internal static class TasteRulesCard
{
    private const double LabelWidth = 46, TextSize = 12.5, LabelSize = 11.5, RowGap = 8;

    public static TasteCard Make(TasteSummary summary)
    {
        var list = new StackPanel();
        Add(list, "Feels", summary.Feels.Length > 0 ? [summary.Feels] : []);
        Add(list, "Rules", summary.Rules);
        Add(list, "Avoid", summary.Avoid.Length > 0 ? [summary.Avoid] : []);
        return new TasteCard(list, Tr("규칙", "Rules"));
    }

    private static void Add(StackPanel list, string label, System.Collections.Generic.IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return;
        var name = Theme.T(label, LabelSize, Theme.P.TextDim, Theme.Semi, false);
        name.Width = LabelWidth;
        name.VerticalAlignment = VerticalAlignment.Top;
        name.Margin = new Thickness(0, 1, 0, 0);
        var text = new StackPanel();
        foreach (string line in lines)
        {
            var t = Theme.T(line, TextSize, Theme.P.Text, Theme.Regular, false);
            t.TextWrapping = TextWrapping.Wrap;
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Margin = new Thickness(0, text.Children.Count > 0 ? 2 : 0, 0, 0);
            text.Children.Add(t);
        }
        var row = new Grid { Margin = new Thickness(0, list.Children.Count > 0 ? RowGap : 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(text, 1);
        row.Children.Add(name);
        row.Children.Add(text);
        list.Children.Add(row);
    }
}
