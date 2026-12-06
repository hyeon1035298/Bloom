using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// 글자 크기 단계: each step of the type scale as a line of sample text at its size (up to a limit) and weight, with its size
/// in px at the left and its role at the right. The tooltip has the whole spec (size/line, tracking).
internal static class TasteScaleCard
{
    private const double SampleMax = 40, SampleMin = 11, SizeWidth = 44, RowPad = 4;

    public static TasteCard Make(TasteSummary summary)
    {
        var list = new StackPanel();
        foreach (var step in summary.Scale) list.Children.Add(Row(step));
        return new TasteCard(list, Tr("글자 크기 단계", "Type scale"));
    }

    private static FrameworkElement Row(TasteStep step)
    {
        double size = Math.Clamp(step.Px, SampleMin, SampleMax);
        var px = Theme.T($"{step.Px:0.#}px", 11, Theme.P.TextFaint, Theme.Regular, false);
        px.FontFamily = Theme.Mono;
        px.Width = SizeWidth;
        px.VerticalAlignment = VerticalAlignment.Center;
        var sample = Theme.T(Tr("다람쥐 Ag", "Quick Ag"), size, Theme.P.Text, FontWeight.FromOpenTypeWeight(Math.Clamp(step.Weight, 1, 999)), true);
        sample.VerticalAlignment = VerticalAlignment.Center;
        var role = Theme.T(step.Role, 11, Theme.P.TextFaint, Theme.Regular, false);
        role.VerticalAlignment = VerticalAlignment.Center;
        role.Margin = new Thickness(10, 0, 0, 0);
        var row = new Grid { Margin = new Thickness(0, RowPad, 0, RowPad), ToolTip = Spec(step), Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(sample, 1);
        Grid.SetColumn(role, 2);
        row.Children.Add(px);
        row.Children.Add(sample);
        row.Children.Add(role);
        return row;
    }

    /// `role · weight · size/line · tracking`, as the canvas labels its own scale.
    public static string Spec(TasteStep step)
    {
        string size = step.Line is { } line ? $"{step.Px:0.#}/{line:0.#}" : $"{step.Px:0.#}";
        return string.Join(" · ", new[] { step.Role, step.Weight.ToString(), size, step.Tracking }.Where(s => s.Length > 0));
    }
}
