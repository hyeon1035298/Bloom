using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A line of the right column ticked by a press anywhere on it: its box (`one`: a round one, for one of several), an
/// optional strong word, the words and what is faint at the end.
internal sealed class StudioCheck : StudioButton
{
    private const double Tall = PickerSpace.Row;

    private readonly TickBox box;

    public StudioCheck(bool on, string words, string? strong = null, string? tail = null, string? tip = null, bool one = false)
    {
        var row = new DockPanel();
        Child = row;
        Role = () => Radii.Row;
        MinHeight = Tall;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        ToolTip = tip;
        box = new TickBox(on, one) { Margin = new Thickness(0, 0, 9, 0) };
        row.Children.Add(box);
        if (tail is not null)
        {
            var end = StudioRow.Meta(tail);
            end.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(end, Dock.Right);
            row.Children.Add(end);
        }
        if (strong is not null)
        {
            var before = Theme.T(strong, TextSize.Row, Theme.P.Text, Theme.Semi, false);
            before.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(before);
        }
        var text = Theme.T(Core.Hangul.KeepAll(words), TextSize.Row, strong is null ? Theme.P.Text : Theme.P.TextDim, Theme.Regular, false);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 5, 0, 5);
        row.Children.Add(text);
        IsOn = () => On;
        Bind(() =>
        {
            if (one && On) return;
            On = !On;
            Ticked?.Invoke(On);
        }, strong is null ? words : $"{strong} {words}");
    }

    /// Pressed: what it is now.
    public event Action<bool>? Ticked;

    public bool On
    {
        get => box.On;
        set
        {
            if (value == box.On) return;
            box.On = value;
            Toggled(this, value);
        }
    }
}
