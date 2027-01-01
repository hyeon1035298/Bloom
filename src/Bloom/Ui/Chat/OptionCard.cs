using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// An offered answer. The number stays on the cap when chosen, so its shortcut is still visible.
internal sealed class OptionCard : InvokeBorder
{
    private readonly TextBlock number;
    private readonly SmoothBorder cap;
    private bool chosen;

    public OptionCard(int at, CardChoice choice, Action pick) : base(pick)
    {
        Role = () => Radii.Raised;
        MinHeight = 60;
        Padding = new Thickness(14, 10, 14, 10);
        number = Theme.Label(at.ToString(CultureInfo.InvariantCulture), 11.5, Theme.P.TextDim, inBorder: true);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        cap = new SmoothBorder
        {
            Width = 22,
            Height = 20,
            Role = () => Radii.Key,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            Child = number,
        };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Wrapped(choice.Label, true));
        if (choice.Description.Length > 0 && choice.Description != choice.Label)
        {
            words.Children.Add(Wrapped(choice.Description, false));
            AutomationProperties.SetHelpText(this, choice.Description);
        }
        Child = new DockPanel { Children = { cap, words } };
        AutomationProperties.SetName(this, choice.Label);
        IsOn = () => Chosen;
        TakePointer();
        TakeKeyboard();
        Look = _ => Paint();
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
    }

    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            Paint();
            Toggled(this, value);
        }
    }

    private static TextBlock Wrapped(string text, bool label)
    {
        var words = Theme.T(Hangul.KeepAll(text), label ? TextSize.Row : TextSize.Aside, label ? Theme.P.Text : Theme.P.TextFaint, Theme.Regular, false);
        words.TextWrapping = TextWrapping.Wrap;
        words.LineHeight = label ? 20 : 18;
        words.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        return words;
    }

    private void Paint()
    {
        Background = chosen ? Theme.P.TileOn : IsMouseOver ? Theme.P.BtnHover : Theme.P.Tile;
        cap.Background = chosen ? Theme.P.Main : Theme.P.TileKey;
        number.Foreground = chosen ? Theme.P.MainInk : Theme.P.TextDim;
    }
}
