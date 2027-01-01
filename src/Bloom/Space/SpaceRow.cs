using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Space;

/// The drive being scanned or the file chosen in the map.
internal sealed class SpaceRow : InvokeBorder
{
    private bool selected;

    public SpaceRow(string name, FrameworkElement content, Action click) : base(click)
    {
        Height = 48;
        Role = () => Radii.Row;
        Child = content;
        AutomationProperties.SetName(this, name);
        IsOn = () => Selected;
        Background = Brushes.Transparent;
        TakePointer();
        ButtonPress.On(this, Paint);
        TakeKeyboard();
    }

    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Paint(IsMouseOver);
            Toggled(this, value);
        }
    }

    private void Paint(bool over) => Background = selected ? Theme.P.PaneOn : over ? Theme.P.Hover : Brushes.Transparent;
}
