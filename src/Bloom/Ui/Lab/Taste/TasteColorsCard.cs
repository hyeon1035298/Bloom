using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// 색: a swatch for each colour of the taste with its hex and role; a click copies the hex.
internal static class TasteColorsCard
{
    private const double SwatchWidth = 74, SwatchHeight = 38;

    public static TasteCard Make(TasteSummary summary, Action<string> copy)
    {
        var wrap = new WrapPanel();
        foreach (var color in summary.Colors) wrap.Children.Add(Swatch(color, copy));
        return new TasteCard(wrap, Tr("색", "Colors"));
    }

    private static FrameworkElement Swatch(TasteColor color, Action<string> copy)
    {
        var chip = new SmoothBorder
        {
            Height = SwatchHeight,
            Role = () => Radii.Row(6),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.Hex)),
            BorderBrush = Theme.P.Edge,
            BorderThickness = new Thickness(1),
        };
        var column = new StackPanel { Width = SwatchWidth, Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
        column.Children.Add(chip);
        var hex = Theme.T(color.Hex.ToUpperInvariant(), 11, Theme.P.Text, Theme.Regular, false);
        hex.FontFamily = Theme.Mono;
        hex.Margin = new Thickness(0, 5, 0, 0);
        column.Children.Add(hex);
        if (color.Role.Length > 0)
        {
            var role = Theme.T(color.Role, 10.5, Theme.P.TextFaint, Theme.Regular, true);
            column.Children.Add(role);
        }
        column.ToolTip = color.Use.Length > 0 ? $"{color.Role}: {color.Use}" : color.Role;
        column.MouseLeftButtonUp += (_, e) =>
        {
            copy(color.Hex.ToUpperInvariant());
            e.Handled = true;
        };
        return column;
    }
}
