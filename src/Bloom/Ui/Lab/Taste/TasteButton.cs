using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The Extract Taste screen's small raised button under a card or in the drop place (브라우저로 열기, 바꾸기, 파일 고르기); the
/// bar's buttons are LabGhostButton.
internal static class TasteButton
{
    private const double SmallHeight = 26;

    /// A glyph and its words on a small raised button.
    public static SmoothBorder Small(char glyph, string label, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var g = Theme.Glyph(glyph, 12, Theme.P.Text);
        g.Margin = new Thickness(0, 1, 7, 0);
        row.Children.Add(g);
        row.Children.Add(Theme.T(label, 12, Theme.P.Text, Theme.Regular, false));
        var b = ButtonLook.Apply(new SmoothBorder
        {
            Height = SmallHeight,
            Role = () => Radii.Control(8, SmallHeight),
            Padding = new Thickness(10, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = row,
        });
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
