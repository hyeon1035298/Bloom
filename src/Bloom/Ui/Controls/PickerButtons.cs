using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The two buttons at the foot of a picker or a small panel: leaving everything as it was (Esc) and the main step.
internal static class PickerButtons
{
    /// The main step, a little lower than a view's (ActionButton.Primary), as the foot it stands in is.
    public static SmoothBorder Apply(string label, string keys, Action click)
    {
        var b = ActionButton.Primary(label, keys, click, compact: true);
        b.Tag = click; // an open picker reads Enter before it reaches this button
        ((InvokeBorder)b).TakeKeyboard();
        b.VerticalAlignment = VerticalAlignment.Center;
        return b;
    }

    /// `Esc 취소`, before the main step.
    public static SmoothBorder Cancel(Action click)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var cap = Keys.Caps("Esc");
        cap.Margin = new Thickness(-Keys.Gap, 0, 8, 0);
        line.Children.Add(cap);
        line.Children.Add(Theme.Label(Tr("취소", "Cancel"), 13, Theme.P.TextDim, inBorder: true));
        var b = new InvokeBorder(click)
        {
            Child = line,
            Height = ActionButton.SmallHeight,
            Role = () => Radii.Control(ActionButton.SmallHeight),
            Padding = new Thickness(13, 0, 13, 0),
            Margin = new Thickness(0, 0, ActionButton.Gap, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, Tr("취소", "Cancel"));
        AutomationProperties.SetAcceleratorKey(b, "Esc");
        b.Tag = click;
        b.TakeKeyboard();
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return b;
    }
}
