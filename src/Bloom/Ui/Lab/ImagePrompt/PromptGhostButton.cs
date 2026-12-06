using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Search;

namespace Bloom.Ui;

/// A small button with no fill until the pointer is over it: a glyph and a word (복사, PNG 저장, 모두 복사). `Flash`
/// shows another word for a moment after what it did (복사됨).
internal sealed class PromptGhostButton : SmoothBorder
{
    private static readonly TimeSpan FlashFor = TimeSpan.FromMilliseconds(1400);

    private readonly TextBlock text;
    private readonly string label;
    private readonly DispatcherTimer back;

    public PromptGhostButton(char glyph, string label, Action click)
    {
        this.label = label;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var g = Theme.Glyph(glyph, 12, Theme.P.TextDim);
        g.Margin = new Thickness(0, 1, 7, 0);
        row.Children.Add(g);
        text = Theme.T(label, 12, Theme.P.TextDim, Theme.Regular, false);
        row.Children.Add(text);
        Height = 28;
        Role = () => Radii.Control(8, 28);
        Padding = new Thickness(10, 0, 10, 0);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Child = row;
        back = new DispatcherTimer { Interval = FlashFor };
        back.Tick += (_, _) =>
        {
            back.Stop();
            text.Text = this.label;
        };
        MouseEnter += (_, _) => Background = Theme.P.Hover;
        MouseLeave += (_, _) => Background = Brushes.Transparent;
        MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
    }

    /// Shows `done` in the place of the word for a moment.
    public void Flash(string done)
    {
        text.Text = done;
        back.Stop();
        back.Start();
    }
}
