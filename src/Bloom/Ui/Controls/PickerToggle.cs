using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A switch with its name before it, both taking the click: in the foot of the model picker, or on a line of its own
/// among the levels.
internal sealed class PickerToggle : InvokeBorder
{
    /// Between two in a row.
    public const double Gap = 24;

    public PickerToggle(string name, bool on, Action toggle) : base(toggle)
    {
        Background = Brushes.Transparent; // the room between the words and the switch takes the click too
        Cursor = Cursors.Hand;
        IsOn = () => on;
        TakeKeyboard();
        Tag = toggle; // Enter while the keyboard is on it (T3ModelMenu.HandleKey)
        Margin = new Thickness(0, 0, Gap, 0);
        VerticalAlignment = VerticalAlignment.Center;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(Theme.Label(name, 13.5, Theme.P.TextDim, inBorder: true));
        line.Children.Add(new Switch(on) { Margin = new Thickness(9, 0, 0, 0), IsHitTestVisible = false });
        Child = line;
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetHelpText(this, on ? Tr("켜짐", "On") : Tr("꺼짐", "Off"));
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            toggle();
        };
    }
}
