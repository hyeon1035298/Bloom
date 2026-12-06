using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// One colour of the reference as a chip: a swatch, its share and its hex. A click copies the hex and the chip says
/// 복사됨 in the accent for a moment.
internal sealed class ColorChip : SmoothBorder
{
    private static readonly TimeSpan CopiedFor = TimeSpan.FromMilliseconds(1400);

    private readonly TextBlock hex;
    private readonly string hexText;
    private readonly DispatcherTimer back;

    public ColorChip(PaletteShare colour, Action<string> copy)
    {
        hexText = colour.Hex;
        var swatch = new SmoothBorder
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(ColorBook.Parse(colour.Hex) ?? Colors.Gray),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
        };
        var share = Theme.T(PaletteViews.Percent(colour.Share), 11.5, Theme.P.Text, Theme.Semi, false);
        share.Margin = new Thickness(0, 0, 7, 0);
        hex = Theme.T(hexText, 11.5, Theme.P.TextDim, Theme.Regular, false);
        hex.FontFamily = Theme.Mono;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(swatch);
        row.Children.Add(share);
        row.Children.Add(hex);
        Height = 26;
        Role = () => Radii.Control(13, 26);
        Padding = new Thickness(8, 0, 10, 0);
        Background = Theme.P.Card;
        BorderThickness = new Thickness(1);
        BorderBrush = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Margin = new Thickness(0, 0, 6, 6);
        ToolTip = Tr("누르면 hex 복사", "Click to copy the hex");
        Child = row;
        back = new DispatcherTimer { Interval = CopiedFor };
        back.Tick += (_, _) => Restore();
        MouseLeftButtonUp += (_, e) =>
        {
            copy(hexText);
            hex.Text = Tr("복사됨", "Copied");
            hex.FontFamily = Theme.Sans;
            hex.Foreground = Theme.P.AccentText;
            BorderBrush = Theme.P.Accent;
            back.Stop();
            back.Start();
            e.Handled = true;
        };
    }

    private void Restore()
    {
        back.Stop();
        hex.Text = hexText;
        hex.FontFamily = Theme.Mono;
        hex.Foreground = Theme.P.TextDim;
        BorderBrush = Brushes.Transparent;
    }
}
