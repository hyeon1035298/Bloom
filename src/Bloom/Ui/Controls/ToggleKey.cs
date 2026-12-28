using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// A key that is on or off (the tray icons shown, what the island shows). On: a raised key with a tick, its text plain.
/// Off: only an outline, its text faint. It is as wide either way.
internal sealed class ToggleKey : SmoothBorder
{
    /// The tick, the room between it and the words, the key's side next to it and the other side. Off, both sides share the
    /// tick's room.
    private const double Tick = 11, TickGap = 6, TickSide = 8, Side = 13, OffSide = (TickSide + Tick + TickGap + Side) / 2;

    private readonly Palette ink;
    private readonly TextBlock text, tick;
    private readonly TextBlock? glyph;
    private bool on, hover, pressed;

    /// The new state, after a click.
    public event Action<bool>? Changed;

    /// `icon`: a glyph before the label (the tray icon a chip shows), '\0' for none; the tick then comes after the label.
    public ToggleKey(string label, bool value, char icon = '\0', Palette? look = null)
    {
        ink = look ?? Theme.P;
        on = value;
        Role = () => Radii.Control(ActionButton.SmallHeight);
        Height = ActionButton.SmallHeight;
        BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand;
        text = Theme.Label(label, 13, ink.TextFaint, inBorder: true);
        tick = Theme.Glyph(G.Check, Tick, ink.Text);
        tick.Width = Tick;
        // the glyphs' ink centred in the key's height beside the label's (InkGlyph, InkText)
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { text } };
        if (icon == '\0')
        {
            tick.Margin = new Thickness(0, 0, TickGap, 0);
            row.Children.Insert(0, tick);
        }
        else
        {
            glyph = Theme.Glyph(icon, 13, ink.TextFaint);
            glyph.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Insert(0, glyph);
            tick.Margin = new Thickness(TickGap, 0, 0, 0);
            row.Children.Add(tick);
        }
        Child = row;
        MouseEnter += (_, _) =>
        {
            hover = true;
            Paint();
        };
        MouseLeave += (_, _) =>
        {
            hover = false;
            pressed = false;
            Paint();
        };
        MouseLeftButtonDown += (_, _) => pressed = true;
        // a click is a press and a release both on the key, not a button let go here that went down elsewhere
        MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            Toggle();
            e.Handled = true;
        };
        AutomationProperties.SetName(this, label);
        Paint();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, Toggle, () => on);

    public bool On => on;

    /// The other state, as a click makes it.
    public void Toggle()
    {
        Reflect(!on);
        Changed?.Invoke(on);
    }

    /// A setting changed elsewhere. Update its face without sending another change back.
    public void Reflect(bool value)
    {
        if (on == value) return;
        on = value;
        Paint();
        InvokeBorder.Toggled(this, on);
    }

    private void Paint()
    {
        Background = on ? hover ? ink.TileOnHover : ink.TileOn : hover ? ink.Hover : Brushes.Transparent;
        BorderBrush = on ? null : ink.Edge;
        text.Foreground = on ? ink.Text : hover ? ink.TextDim : ink.TextFaint;
        if (glyph is not null) glyph.Foreground = text.Foreground;
        tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Padding = !on ? new Thickness(OffSide, 0, OffSide, 0) : glyph is null ? new Thickness(TickSide, 0, Side, 0) : new Thickness(Side, 0, TickSide, 0);
        AutomationProperties.SetItemStatus(this, on ? Tr("켜짐", "On") : Tr("꺼짐", "Off"));
    }
}
