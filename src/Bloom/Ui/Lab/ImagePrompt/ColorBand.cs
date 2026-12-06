using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// The reference's colours: a band whose parts are as wide as each colour's share, and under it a chip per colour that
/// copies its hex.
internal sealed class ColorBand : StackPanel
{
    private const double BandHeight = 12, LabelGap = 8, BandGap = 10;

    public ColorBand(IReadOnlyList<PaletteShare> palette, Func<string, bool> copy)
    {
        var head = new Grid { Margin = new Thickness(0, 0, 0, LabelGap) };
        head.Children.Add(Theme.T(Tr("색", "Colours"), 11.5, Theme.P.TextDim, Theme.Regular, false));
        var hint = Theme.T(Tr("눌러 복사", "Click to copy"), 11.5, Theme.P.TextFaint, Theme.Regular, false);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(hint);
        Children.Add(head);
        var band = new Grid { Height = BandHeight };
        var parts = new Grid();
        foreach (var c in palette)
        {
            parts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(c.Share, 0.01), GridUnitType.Star) });
            var part = new Border { Background = new SolidColorBrush(ColorBook.Parse(c.Hex) ?? Colors.Gray) };
            Grid.SetColumn(part, parts.ColumnDefinitions.Count - 1);
            parts.Children.Add(part);
        }
        band.Children.Add(new SmoothBorder { CornerRadius = new CornerRadius(BandHeight / 2), Child = parts, ClipToBounds = true });
        Children.Add(band);
        var chips = new WrapPanel { Margin = new Thickness(0, BandGap, 0, 0) };
        foreach (var c in palette) chips.Children.Add(new ColorChip(c, copy));
        Children.Add(chips);
    }
}
