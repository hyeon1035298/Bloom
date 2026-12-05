using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A key that is on or off (the tray icons shown, what the island shows). On: a raised key, its text plain. Off: only an
/// outline, its text faint.
internal sealed class ToggleKey : SmoothBorder
{
    private readonly TextBlock text;
    private readonly TextBlock? glyph;
    private bool on, hover, pressed;

    /// The new state, after a click.
    public event Action<bool>? Changed;

    /// `icon`: a glyph before the label (the tray icon a chip shows), '\0' for none.
    public ToggleKey(string label, bool value, char icon = '\0')
    {
        on = value;
        CornerRadius = Radii.Control(8, 28);
        Height = 28;
        Padding = new Thickness(12, 0, 12, 0);
        BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand;
        text = Theme.Label(label, 12, Theme.P.TextFaint, Theme.Medium, inBorder: true);
        if (icon == '\0') Child = text;
        else
        {
            // the glyph's ink centred in the key's height beside the label's (InkGlyph, InkText)
            Padding = new Thickness(9, 0, 12, 0);
            glyph = Theme.Glyph(icon, 13, Theme.P.TextFaint);
            glyph.Margin = new Thickness(0, 0, 6, 0);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(glyph);
            row.Children.Add(text);
            Child = row;
        }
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
            on = !on;
            Paint();
            Changed?.Invoke(on);
            e.Handled = true;
        };
        Paint();
    }

    public bool On => on;

    private void Paint()
    {
        if (on)
        {
            Background = hover ? Theme.P.BtnHover : Theme.P.Btn;
            BorderBrush = Theme.P.BtnEdge;
            TopLine = Theme.P.BtnTop;
            BottomLine = Theme.P.BtnBottom;
        }
        else
        {
            Background = hover ? Theme.P.Card : Brushes.Transparent;
            BorderBrush = Theme.P.Edge;
            TopLine = BottomLine = null;
        }
        text.Foreground = on ? Theme.P.Text : hover ? Theme.P.TextDim : Theme.P.TextFaint;
        if (glyph is not null) glyph.Foreground = text.Foreground;
    }
}
