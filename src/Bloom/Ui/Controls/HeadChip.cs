using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// A chip at the right of the launcher's search line: what the view is set to (the chat's model, the kind of file), with
/// a small ▾ when a click opens a list to choose from. Several stand in a row, each Gap from the next.
internal static class HeadChip
{
    public const double Height = 30, Gap = 6;

    /// Between what is in a chip: its icon, its words, its arrow.
    private const double Inner = 6;

    /// `icon` before the words (an AI's mark at AiMark.Size, a glyph); `opens`: the ▾ after them; `accent`: it stands for
    /// something going on (an answer being written) rather than for a choice.
    public static SmoothBorder Make(string label, Action click, FrameworkElement? icon = null, bool opens = false, bool accent = false, string? keys = null, bool flat = false)
    {
        var name = Theme.Label(label, 13, Theme.P.Text, ellipsis: true, inBorder: true);
        var line = new ChipContent { Yields = name, HorizontalAlignment = HorizontalAlignment.Center };
        if (icon is not null)
        {
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, Inner, 0);
            line.Children.Add(icon);
        }
        if (keys is not null)
        {
            var caps = Keys.Caps(keys, KeyTone.OnTile);
            caps.Margin = new Thickness(-Keys.Gap, 0, Inner, 0);
            line.Children.Add(caps);
        }
        line.Children.Add(name);
        if (opens)
        {
            var arrow = Theme.Glyph(G.Down, 9, accent ? Theme.P.Text : Theme.P.TextFaint);
            arrow.Margin = new Thickness(Inner, 0, 0, 0);
            line.Children.Add(arrow);
        }
        var chip = new InvokeBorder(click)
        {
            Child = line,
            Height = Height,
            Role = () => Radii.Control(Height),
            Padding = new Thickness(9, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(chip, label);
        if (keys is not null) AutomationProperties.SetAcceleratorKey(chip, keys);
        chip.TakeKeyboard();
        if (!flat)
        {
            if (accent) ButtonLook.OnPlane(chip);
            else ButtonLook.Chip(chip);
        }
        chip.TakePointer(plane: flat, tileIcon: icon);
        return chip;
    }
}
