using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Lines to choose from for a block, or for all of them: a caption with options in a row, a switch, a step. A menu beside
/// the block has them one under the other (HomeMenu), 홈 편집's panel on cards (HomePanel).
internal sealed class HomeChoices : StackPanel
{
    /// From a card's side, or a menu's, to the words.
    public const double Side = 16;
    private const double CardGap = 10, RowHigh = 36;

    private readonly bool cards;
    private readonly List<(FrameworkElement Button, Action Select, Action<int>? Nudge)> choices = [];
    private Panel into; // where the next line goes

    public HomeChoices(bool cards)
    {
        this.cards = cards;
        FocusManager.SetIsFocusScope(this, true);
        into = cards ? Card() : this;
    }

    /// The name of what is chosen for, and its size at the line's end.
    public void Head(string title, string? size = null)
    {
        var head = new DockPanel();
        if (size is not null)
        {
            var tally = Theme.T(size, TextSize.Aside, Theme.P.TextDim);
            tally.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(tally, Dock.Right);
            head.Children.Add(tally);
        }
        head.Children.Add(Theme.T(title, 15, Theme.P.Text, FontWeights.SemiBold));
        into.Children.Add(head);
    }

    public void First(int index = 0)
    {
        if (choices.Count == 0) return;
        var choice = choices[Math.Clamp(index, 0, choices.Count - 1)].Button;
        FocusManager.SetFocusedElement(this, choice);
        choice.Focus();
        choice.BringIntoView();
    }

    /// The choice that has the keyboard, or had it last; -1: none.
    public int Index => choices.FindIndex(b => b.Button == FocusManager.GetFocusedElement(this));

    public void Select()
    {
        if (Index is >= 0 and var at) choices[at].Select();
    }

    public void Step(int by)
    {
        if (choices.Count > 0) First((Index + by + choices.Count) % choices.Count);
    }

    /// The value on the line that has the keyboard a step on (Level); false: it is on none.
    public bool Nudge(int by)
    {
        if (Index is not (>= 0 and var at) || choices[at].Nudge is not { } nudge) return false;
        nudge(by);
        return true;
    }

    public void Title(string words)
    {
        var label = Theme.T(words, TextSize.Aside, Theme.P.TextDim);
        label.Margin = new Thickness(0, into.Children.Count == 0 ? 0 : 16, 0, 7);
        into.Children.Add(label);
    }

    /// Words under a choice that say more of it.
    public void Note(string words)
    {
        var note = Theme.T(Hangul.KeepAll(words), TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
        note.TextWrapping = TextWrapping.Wrap;
        note.LineHeight = 18;
        note.Margin = new Thickness(0, into.Children.Count == 0 ? 0 : 6, 0, 0);
        into.Children.Add(note);
    }

    /// What follows is another kind of choice: under a line, or on a card of its own.
    public void Part()
    {
        if (cards) into = Card();
        else into.Children.Add(new Border { Height = 1, Background = Theme.P.Line, Margin = new Thickness(0, 12, 0, 8) });
    }

    private StackPanel Card()
    {
        var lines = new StackPanel();
        Children.Add(new SmoothBorder { Background = Theme.P.Card, CornerRadius = Radii.Card, Padding = new Thickness(Side, 14, Side, 14), Margin = new Thickness(0, Children.Count == 0 ? 0 : CardGap, 0, 0), Child = lines });
        return lines;
    }

    public void Item(FrameworkElement element) => into.Children.Add(element);

    public void Switch(char icon, string words, bool on, Action change)
    {
        var row = new DockPanel { Margin = new Thickness(6, 0, 6, 0), Children = { Icon(icon) } };
        var check = Theme.Glyph(G.Check, 14, Theme.P.Text);
        check.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        DockPanel.SetDock(check, Dock.Right);
        row.Children.Add(check);
        row.Children.Add(Theme.T(words, 14, Theme.P.Text));
        var toggle = Choice(words, row, false, change, RowHigh);
        toggle.IsOn = () => on;
        into.Children.Add(toggle);
    }

    public void Row(char icon, string words, Action click, string? value = null, bool opens = false)
    {
        var group = new DockPanel { Margin = new Thickness(6, 0, 6, 0), Children = { Icon(icon) } };
        if (opens)
        {
            var arrow = Theme.Glyph(G.Right, 10, Theme.P.TextDim);
            arrow.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(arrow, Dock.Right);
            group.Children.Add(arrow);
        }
        if (!string.IsNullOrEmpty(value))
        {
            var note = Theme.T(value, TextSize.Aside, Theme.P.TextDim);
            note.MaxWidth = 136;
            DockPanel.SetDock(note, Dock.Right);
            group.Children.Add(note);
        }
        group.Children.Add(Theme.T(words, 14, Theme.P.Text));
        into.Children.Add(Choice(words, group, false, click, RowHigh));
    }

    private static TextBlock Icon(char icon)
    {
        var glyph = Theme.Glyph(icon, 15, Theme.P.TextDim);
        glyph.Width = 19;
        glyph.Margin = new Thickness(0, 0, 10, 0);
        return glyph;
    }

    /// One row of captions, or of little pictures with captions, each as wide as the next.
    public void Pick<T>(IReadOnlyList<T> list, T current, Func<T, string> name, Action<T> change,
        Func<T, bool, FrameworkElement>? picture = null, bool separate = false)
    {
        var line = new UniformGrid { Rows = 1, Columns = list.Count };
        foreach (var value in list)
        {
            bool on = EqualityComparer<T>.Default.Equals(current, value);
            var label = name(value);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (picture is not null)
                stack.Children.Add(new Border { Height = 35, Margin = new Thickness(0, 0, 0, 3), Child = picture(value, on) });
            var caption = Theme.T(label, picture is null ? 13 : 11.5, on ? Theme.P.Text : Theme.P.TextDim);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(caption);
            var option = Choice(label, stack, on, () => change(value), picture is null ? 30 : 62);
            if (picture is not null) option.Margin = new Thickness(1, 0, 1, 0);
            line.Children.Add(option);
        }
        into.Children.Add(new SmoothBorder
        {
            CornerRadius = Radii.Row,
            Child = line,
            Padding = picture is null ? new Thickness(1) : default,
            Background = separate ? null : Theme.P.Btn,
        });
    }

    /// A whole number up to `most` on a line, in percent at its end; `mark`: what it is without a choice. `moved` at every
    /// change, `kept` once it is let go.
    public void Level(string label, int value, int most, int mark, Action<int> moved, Action<int> kept)
    {
        const int byKey = 5;
        var words = Theme.T("", 13, Theme.P.Text, ellipsis: false);
        words.MinWidth = 40;
        words.TextAlignment = TextAlignment.Right;
        words.VerticalAlignment = VerticalAlignment.Center;
        WideSlider slider = null!;
        slider = new WideSlider(value, null, 0, most) { Height = 24, Mark = mark, Says = () => Say(slider.Value) };
        AutomationProperties.SetName(slider, label);
        TutorialParts.TabStop(slider, Radii.Row);
        void Show(int v)
        {
            words.Text = Say(v);
            moved(v);
        }
        slider.Moved += Show;
        slider.Settled += () => kept(slider.Value);
        words.Text = Say(slider.Value);
        choices.Add((slider, () => { }, by =>
        {
            int was = slider.Value;
            slider.Value = was + by * byKey;
            if (slider.Value == was) return;
            Show(slider.Value);
            kept(slider.Value);
        }
        ));
        DockPanel.SetDock(words, Dock.Right);
        into.Children.Add(new DockPanel { Height = 32, Children = { words, slider } });

        static string Say(int v) => $"{v}%";
    }

    private InvokeBorder Choice(string label, FrameworkElement child, bool selected, Action click, double height)
    {
        var button = new InvokeBorder(click)
        {
            Child = child,
            Height = height,
            Background = selected ? Theme.P.Selected : Brushes.Transparent,
            CornerRadius = Radii.Row,
            ToolTip = label,
        };
        AutomationProperties.SetName(button, label);
        button.TakePointer();
        button.TakeKeyboard();
        void Paint() => button.Background = selected ? Theme.P.Selected : button.IsMouseOver || button.IsKeyboardFocusWithin ? Theme.P.Hover : Brushes.Transparent;
        button.MouseEnter += (_, _) => Paint();
        button.MouseLeave += (_, _) => Paint();
        button.IsKeyboardFocusWithinChanged += (_, _) => Paint();
        choices.Add((button, click, null));
        return button;
    }
}
