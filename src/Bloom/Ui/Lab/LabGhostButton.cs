using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// The lab's small button with no fill until the pointer is over it: a glyph (when it has one) and a word, as the
/// window's bar tools (다시 하기, 보고서 열기, 이미지 바꾸기) and a result's 복사 and PNG 저장. `Flash` shows another word for a
/// moment after what it did (복사됨).
internal sealed class LabGhostButton : SmoothBorder
{
    public const double KeyHeight = 28;

    private readonly TextBlock text;
    private readonly DispatcherTimer back;
    private string label;

    public LabGhostButton(char? glyph, string label, Action click)
    {
        this.label = label;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (glyph is { } g)
        {
            var mark = Theme.Glyph(g, 12, Theme.P.TextDim);
            mark.Margin = new Thickness(0, 1, 7, 0);
            row.Children.Add(mark);
        }
        text = Theme.T(label, 12, Theme.P.TextDim, Theme.Regular, false);
        row.Children.Add(text);
        Height = KeyHeight;
        Role = () => Radii.Control(8, KeyHeight);
        Padding = new Thickness(10, 0, 10, 0);
        Background = Brushes.Transparent;
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = Cursors.Hand;
        Child = row;
        back = new DispatcherTimer { Interval = LabClipboard.FlashFor };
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

    /// A 복사 key: `copy` puts its text or picture on the clipboard (true when it did) and the key says 복사됨.
    public static LabGhostButton Copying(string label, Func<bool> copy)
    {
        LabGhostButton? key = null;
        key = new LabGhostButton(Search.G.Copy, label, () =>
        {
            if (copy()) key!.Flash(LabClipboard.Done);
        });
        return key;
    }

    /// The word on the button.
    public string Label
    {
        get => label;
        set
        {
            label = value;
            back.Stop();
            text.Text = value;
        }
    }

    /// Shows `done` in the place of the word for a moment.
    public void Flash(string done)
    {
        text.Text = done;
        back.Stop();
        back.Start();
    }
}
