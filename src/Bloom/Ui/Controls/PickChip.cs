using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// The closed state of a picker: a chip that says what is chosen now, the folder or the model with its thinking level,
/// and opens the list. The same two stand in quick AI's search line, in the chat window's composer and in T3에서 이어
/// 하기, a little larger in the latter two. While its picker is open the chip stays lit (Held).
internal sealed class PickChip : SmoothBorder
{
    /// Quick AI's, as the search line's other chips (HeadChip), and the composer's.
    private const double LinePad = 9, LineGap = 8;
    private const double BoxPad = 12, BoxGap = 10;
    internal const double BoxHeight = ActionButton.SmallHeight;

    /// The chip's words.
    private const double WordsSize = 13;

    /// From the model to its thinking level.
    private const double LevelGap = 6;

    /// A longer folder or model name ends in an ellipsis (the whole one is on the tooltip).
    private const double MostWords = 140;

    private readonly TextBlock arrow = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);

    private readonly Action open;
    private readonly bool inBox;

    private bool held;

    private PickChip(PickerKind opens, FrameworkElement? icon, string words, string? level, Action open, bool inBox)
    {
        (this.open, this.inBox) = (open, inBox);
        double height = inBox ? BoxHeight : HeadChip.Height, gap = inBox ? BoxGap : LineGap;
        var line = new ChipContent();
        if (icon is not null)
        {
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, gap, 0);
            line.Children.Add(icon);
        }
        var name = Theme.Label(words, WordsSize, Theme.P.Text, ellipsis: true, inBorder: true);
        name.MaxWidth = MostWords;
        line.Yields = name;
        line.Children.Add(name);
        if (level is not null)
        {
            var deep = Theme.Label(level, WordsSize, Theme.P.TextDim, inBorder: true);
            deep.Margin = new Thickness(LevelGap, 0, 0, 0);
            line.Children.Add(deep);
        }
        arrow.Margin = new Thickness(gap, 1, 0, 0);
        line.Children.Add(arrow);

        Child = line;
        Height = height;
        Role = () => Radii.Control(height);
        double pad = inBox ? BoxPad : LinePad;
        Padding = new Thickness(pad, 0, pad, 0);
        BorderThickness = new Thickness(1);
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        Tag = opens;
        AutomationProperties.SetName(this, level is null ? words : words + " " + level);
        Look = _ => Paint();
        ButtonPress.On(this, _ => Paint(), icon);
        // a click that closed something is used up (OutsidePress), but for one from picker to picker
        AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.Handled && !PickerPopup.MovesTo(opens)) return;
            e.Handled = true;
            open();
        }), true);
        if (!inBox) return; // quick AI's Tab asks, it moves nowhere
        Focusable = true;
        FocusVisualStyle = null; // lit instead
        GotKeyboardFocus += (_, _) => Paint();
        LostKeyboardFocus += (_, _) => Paint();
        KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space or Key.Down)) return;
            e.Handled = true;
            open();
        };
    }

    /// A language or translation model, in a line of short names with no icons.
    public static PickChip Choice(string name, Action open) => new(PickerKind.None, null, name, null, open, true);

    /// The folder a new conversation works in. `inBox`: in a composer.
    public static PickChip Folder(string name, Action open, bool inBox) =>
        new(PickerKind.Folder, Theme.Glyph(G.Folder, 13, Theme.P.TextDim), name, null, open, inBox);

    /// The model with its level; `kind`: whose it is (AiMark.KindOf).
    public static PickChip Model(string? kind, string name, string? level, Action open, bool inBox) =>
        new(PickerKind.Model, AiMark.Of(kind), name, level, open, inBox);

    /// What can no longer be chosen, in a chip's place (the folder of a conversation that has started): its icon and
    /// words alone, dim, with no plate to press.
    public static FrameworkElement Fixed(FrameworkElement? icon, string words, string tip, bool inBox)
    {
        var line = new ChipContent { Height = inBox ? BoxHeight : HeadChip.Height, Margin = new Thickness(FixedPad, 0, FixedPad, 0), VerticalAlignment = VerticalAlignment.Center, Background = System.Windows.Media.Brushes.Transparent, ToolTip = tip };
        if (icon is not null)
        {
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, inBox ? BoxGap : LineGap, 0);
            line.Children.Add(icon);
        }
        var name = Theme.T(words, WordsSize, Theme.P.TextDim);
        name.MaxWidth = MostWords;
        name.VerticalAlignment = VerticalAlignment.Center;
        line.Yields = name;
        line.Children.Add(name);
        AutomationProperties.SetName(line, words);
        return line;
    }

    private const double FixedPad = 8;

    /// A chip (or Fixed's words) in a line with little room: `most` of its name (0: its icon alone), and the model's
    /// `level` or not. Its automation name keeps them all.
    public static void Shorten(UIElement chip, double most, bool level)
    {
        if ((chip is PickChip c ? c.Child : chip) is not Panel { Children: [_, TextBlock name, ..] } line) return;
        name.MaxWidth = Math.Min(most, MostWords);
        name.Visibility = most > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (line.Children is [_, _, TextBlock deep, _]) deep.Visibility = level ? Visibility.Visible : Visibility.Collapsed;
        // measured again as far as the line that holds the chip: a part tells what is round it only once it is measured
        name.InvalidateMeasure();
        line.InvalidateMeasure();
        chip.InvalidateMeasure();
    }

    /// Its picker is open.
    public bool Held
    {
        get => held;
        set
        {
            held = value;
            Paint();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, open);

    /// In a composer it lies on that field, elsewhere on the window itself.
    private void Paint()
    {
        if (held)
        {
            Background = Theme.P.TileOn;
            BorderBrush = null;
            return;
        }
        bool lit = IsMouseOver || IsKeyboardFocused;
        if (inBox) ButtonLook.Button(this, lit);
        else ButtonLook.Chip(this, lit);
    }
}
