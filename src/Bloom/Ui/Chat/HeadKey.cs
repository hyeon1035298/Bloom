using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// A key in the chat window's head: a glyph and its words on the frame (T3에서
/// 열기, T3에서 이어 하기).
internal static class HeadKey
{
    public const double Height = 30;

    private const double Text = 13;

    private const double Mark = 13, Gap = 8;

    public static SmoothBorder Make(char glyph, string label, string? tip, Action click)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var mark = Theme.Glyph(glyph, Mark, Theme.P.TextDim);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, Gap, 0);
        line.Children.Add(mark);
        line.Children.Add(Theme.Label(label, Text, Theme.P.Text, inBorder: true));
        var key = ButtonLook.OnFrame(new SmoothBorder
        {
            Child = line,
            Height = Height,
            Role = () => Radii.Control(Height),
            Padding = new(10, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = tip,
        });
        key.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return key;
    }

    /// The head's 더보기: its three dots on a square that lights up under the pointer.
    public static SmoothBorder More(string tip, Action<FrameworkElement> open)
    {
        const double glyph = 16;
        double before = 8;
        SmoothBorder key = null!;
        key = GlassFrame.HeadButton(MoreGlyph, tip, () => open(key));
        ((TextBlock)key.Child).FontSize = glyph;
        key.Width = key.Height = Height;
        key.Role = () => Radii.Control(Height);
        key.Margin = new Thickness(before, 0, 0, 0);
        return key;
    }

    /// Segoe Fluent's "More".
    private const char MoreGlyph = '\uE712';
}
