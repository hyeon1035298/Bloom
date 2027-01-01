using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A key in the chat window's head: a glyph and its words in a thin line (T3에서 열기, T3에서 이어 하기).
internal static class HeadKey
{
    public const double Height = 28;

    private const double Text = 13;

    private const double Mark = 12, Gap = 7;

    /// The dots of 더보기, and the room before them.
    private const double Dots = 15, DotsGap = 6;

    public static SmoothBorder Make(char glyph, string label, string? tip, Action click)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var mark = Theme.Glyph(glyph, Mark, Theme.P.TextDim);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, Gap, 0);
        line.Children.Add(mark);
        line.Children.Add(Theme.Label(label, Text, Theme.P.Text, Theme.Medium, inBorder: true));
        var key = ButtonLook.OnFrame(new InvokeBorder(click)
        {
            Child = line,
            Height = Height,
            Role = () => Radii.Control(Height),
            Padding = new(9, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = tip,
        });
        key.BorderBrush ??= Theme.P.Edge; // a style whose frame has pieces of glass gives it their rim
        AutomationProperties.SetName(key, label);
        key.TakePointer();
        key.TakeKeyboard();
        return key;
    }

    /// The head's 더보기: its three dots on a square that lights up under the pointer.
    public static SmoothBorder More(string tip, Action<FrameworkElement> open)
    {
        SmoothBorder key = null!;
        key = GlassFrame.HeadButton(MoreGlyph, tip, () => open(key));
        ((TextBlock)key.Child).FontSize = Dots;
        key.Width = key.Height = Height;
        key.Role = () => Radii.Control(Height);
        key.Margin = new Thickness(DotsGap, 0, 0, 0);
        return key;
    }

    /// Segoe Fluent's "More".
    private const char MoreGlyph = '\uE712';
}
