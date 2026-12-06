using System.Windows;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// A patch of one colour with a hairline round it, so a colour near the page's own still shows its edge: the lab's
/// colour chips, the style's colour cards and the frame's background chip and its presets.
internal sealed class ColourSwatch : SmoothBorder
{
    private readonly SolidColorBrush fill = new(Colors.Transparent);

    /// `hex` as "#RRGGBB" (or "#RGB"); one that can't be read shows grey.
    public ColourSwatch(string hex, double width, double height, CornerRadius corner)
    {
        Width = width;
        Height = height;
        CornerRadius = corner;
        Background = fill;
        BorderBrush = Theme.P.EdgeStrong;
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        Show(hex);
    }

    /// Shows `hex` ("#RRGGBB") in place of the colour it had.
    public void Show(string hex) => fill.Color = ColorBook.Parse(hex) ?? Colors.Gray;
}
