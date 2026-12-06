using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The buttons of the 스타일 따기 screen: one with no fill until hovered for the window's bar (브라우저로 열기, 다시 하기), and a
/// small filled one for under a card.
internal static class TasteButton
{
    private const double GhostHeight = 30, SmallHeight = 26;

    /// A glyph and its words, faint, filled only under the pointer.
    public static SmoothBorder Ghost(char glyph, string label, Action click)
    {
        var b = Make(glyph, label, 12, Theme.P.TextDim, GhostHeight, new Thickness(10, 0, 10, 0), click);
        b.Background = Brushes.Transparent;
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        return b;
    }

    /// A small raised button (under a card).
    public static SmoothBorder Small(char glyph, string label, Action click)
    {
        var b = Make(glyph, label, 12, Theme.P.Text, SmallHeight, new Thickness(10, 0, 11, 0), click);
        ButtonLook.Apply(b);
        return b;
    }

    /// The button as a control that can be switched off (nothing to open yet): dimmed and deaf.
    public static void Enable(UIElement button, bool on)
    {
        button.IsHitTestVisible = on;
        button.Opacity = on ? 1 : 0.4;
    }

    private static SmoothBorder Make(char glyph, string label, double size, Brush ink, double height, Thickness padding, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var g = Theme.Glyph(glyph, size, ink);
        g.Margin = new Thickness(0, 1, 7, 0);
        row.Children.Add(g);
        row.Children.Add(Theme.T(label, size, ink, Theme.Regular, false));
        var b = new SmoothBorder
        {
            Height = height,
            Role = () => Radii.Control(8, height),
            Padding = padding,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = row,
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
