using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A row on a region of the system window: `lead` at its left and its `ends` at its right, the last one first. `press`:
/// what a press on it does; null: only what is on it can be pressed.
internal sealed class SystemRow : InvokeBorder
{
    private readonly bool pressed;

    public SystemRow(double height, UIElement lead, Action? press, params ReadOnlySpan<FrameworkElement> ends) : this(false, height, lead, press, ends)
    {
    }

    /// One that stands for itself, not one of a list (SystemPieces.Each): all of a plane where the style has those apart.
    public static SystemRow Alone(UIElement lead, Action press, params ReadOnlySpan<FrameworkElement> ends) =>
        new(SystemLines.Apart is not null, SystemLines.Row, lead, press, ends);

    private SystemRow(bool whole, double height, UIElement lead, Action? press, ReadOnlySpan<FrameworkElement> ends) : base(press ?? (() => { }))
    {
        pressed = press is not null;
        Height = height;
        double side = whole ? SystemLines.In : SystemLines.RowIn;
        Padding = new Thickness(side, 0, side, 0);
        Role = whole ? () => Radii.Tile : () => Radii.Row;
        var across = new DockPanel();
        foreach (var end in ends)
        {
            DockPanel.SetDock(end, Dock.Right);
            across.Children.Add(end);
        }
        across.Children.Add(lead);
        Child = across;
        if (!pressed) return;
        TakePointer(plane: true);
        TakeKeyboard();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => pressed ? base.OnCreateAutomationPeer() : new FrameworkElementAutomationPeer(this);
}
