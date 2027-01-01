using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// One line of the AI chat window's side: a mark in a box of its own, the words, and what is said at the end (when it
/// was last used, how many a folder holds, an arrow into another place). The lines at the side's head, conversations,
/// T3's threads, groups and projects are all this one row, so their marks and words stand under each other. The chosen
/// one shows by its plane and the weight of its words. What can be done with a row takes the place of its end under the pointer, and is made
/// only then, as a list holds many rows.
internal sealed class SideRow : SmoothBorder
{
    /// Between a mark at a row's end and the words after it.
    private const double EndMarkGap = 7;

    private readonly FrameworkElement title;
    private readonly FrameworkElement? end;
    private readonly Grid cells = new();
    private readonly ColumnDefinition leadColumn = new();
    private readonly Border leadBox = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly double inside;
    private readonly bool small;
    private Func<IReadOnlyList<SmoothBorder>>? actions;
    private StackPanel? tools;
    private bool chosen, under, target;
    private bool lit; // its chosen look is on (SelectedTone)
    private Action? press;
    private Func<bool>? isOn;
    public object? FocusKey { get; private set; }

    /// `lead`: its mark, centred in the box before the words. `inside`: how much further in it starts (a group's).
    public SideRow(FrameworkElement? lead, FrameworkElement title, FrameworkElement? end = null, double inside = 0)
    {
        this.title = title;
        this.end = end;
        this.inside = inside;
        small = title is TextBlock words && words.FontSize == SideSpace.End;
        cells.ColumnDefinitions.Add(leadColumn);
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (lead is not null)
        {
            lead.HorizontalAlignment = HorizontalAlignment.Center;
            lead.VerticalAlignment = VerticalAlignment.Center;
            leadBox.Child = lead;
            cells.Children.Add(leadBox);
        }
        title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(title, 1);
        cells.Children.Add(title);
        if (end is not null)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            end.Margin = new Thickness(SideSpace.Gap, 0, 0, 0);
            Grid.SetColumn(end, 2);
            cells.Children.Add(end);
        }
        Child = cells;
        Cursor = Cursors.Hand;
        Role = () => Radii.Row;
        Look = _ => Place();
        MouseEnter += (_, _) => Under(true);
        MouseLeave += (_, _) => Under(IsKeyboardFocusWithin);
    }

    /// A row with the keyboard offers the same actions as one under the pointer. Tab reaches those buttons;
    /// the arrows skip them to walk the list. A row being renamed leaves the keys to its name field.
    public void TakeKeyboard(Action run, object? focusKey = null, Func<bool>? on = null)
    {
        press = run;
        isOn = on;
        FocusKey = focusKey;
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, run, enter: true);
        IsKeyboardFocusWithinChanged += (_, _) => Under(IsKeyboardFocusWithin || IsMouseOver);
        if (focusKey is not null) KeyDown += Move;
    }

    private void Move(object sender, KeyEventArgs e)
    {
        if (!IsKeyboardFocused || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Down or Key.Up) || Parent is not Panel list) return;
        int step = e.Key == Key.Down ? 1 : -1;
        e.Handled = true;
        for (int i = list.Children.IndexOf(this) + step; i >= 0 && i < list.Children.Count; i += step)
            if (list.Children[i] is SideRow { Focusable: true, IsVisible: true } row && row.Focus()) return;
    }

    protected override AutomationPeer? OnCreateAutomationPeer() =>
        press is null ? base.OnCreateAutomationPeer() : new Peer(this, press, isOn);

    private sealed class Peer(SideRow row, Action run, Func<bool>? on) : InvokeBorder.Peer(row, run, on)
    {
        protected override string GetNameCore() => ((SideRow)Owner).title is TextBlock words ? words.Text : base.GetNameCore();
        protected override string GetItemStatusCore() => ((SideRow)Owner).Chosen ? Tr("선택됨", "Selected") : base.GetItemStatusCore();
    }

    /// A line of words alone after a mark, as the side's own lines are.
    public static TextBlock Title(string text, Brush? ink = null) => Theme.T(text, SideSpace.Words, ink ?? Theme.P.Text, Theme.Regular);

    /// What a row says at its end, faint unless it asks for the user.
    public static TextBlock End(string text, Brush? ink = null) => Theme.T(text, SideSpace.End, ink ?? Theme.P.TextOnFrame, Theme.Regular, false);

    /// The same after a mark of its own (a ring while it works).
    public static StackPanel End(FrameworkElement mark, TextBlock words)
    {
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, EndMarkGap, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, words } };
    }

    /// What can be done with it: small buttons in place of its end while the pointer is on it.
    public Func<IReadOnlyList<SmoothBorder>>? Actions
    {
        get => actions;
        set
        {
            actions = value;
            if (tools is not null) cells.Children.Remove(tools);
            tools = null;
        }
    }

    /// The one that is open.
    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            ChoiceOutline = chosen;
            Paint();
        }
    }

    /// A conversation dragged over it would go into it.
    public bool Target
    {
        get => target;
        set
        {
            target = value;
            Paint();
        }
    }

    private void Under(bool on)
    {
        under = on;
        Paint();
        if (on && tools is null && actions?.Invoke() is { Count: > 0 } made)
        {
            tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(ToolsGap, 0, -ToolsGap, 0) };
            foreach (var b in made) tools.Children.Add(b);
            Grid.SetColumn(tools, 2);
            cells.Children.Add(tools);
        }
        if (tools is null) return;
        tools.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (end is not null) end.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    }

    /// Before the first of its buttons, and how far the last one's box goes past the row's end, so that its glyph and not
    /// its box stands where the words ended.
    private const double ToolsGap = 6;

    private void Place()
    {
        Height = SideSpace.Row;
        Margin = new Thickness(SideSpace.Edge, 0, SideSpace.Edge, 0);
        Padding = new Thickness(SideSpace.Pad + inside, 0, SideSpace.Pad, 0);
        leadBox.Width = SideSpace.Lead;
        leadColumn.Width = new GridLength(SideSpace.Lead + SideSpace.Gap);
        if (title is TextBlock words) words.FontSize = small ? SideSpace.End : SideSpace.Words;
        Paint();
    }

    private void Paint()
    {
        if (lit != chosen) SelectedTone.Set(cells, lit = chosen);
        if (title is TextBlock words && !small) words.FontWeight = chosen ? Theme.Medium : Theme.Regular;
        Background = chosen ? Theme.P.Selected : Brushes.Transparent;
        if (target) Background = Theme.P.AccentSoft;
        else if (under && !chosen) Background = Theme.P.Hover;
    }
}
