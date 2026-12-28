using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The settings on 작업표시줄 꾸미기's card in lines: a name at the start and its control at the end.
/// Each line is a Tab stop with the ring: ← → change it, Space and Enter flip a switch or go round a choice.
internal sealed class TaskbarEditRows : StackPanel
{
    private readonly List<Dropdown> lists = new();

    /// Closes a list left open (the lines are made anew, or go).
    public void CloseLists()
    {
        foreach (var l in lists) l.Close();
    }

    public bool ListOpen => lists.Exists(l => l.IsOpen);

    /// Keys while one of its lists is open; false: none is.
    public bool ListKey(Key key) => lists.Find(l => l.IsOpen) is { } open && open.HandleKey(key);

    /// A heading over the lines after it.
    public void Heading(string text)
    {
        var t = Theme.T(text, TextSize.Row, Theme.P.Text, Theme.Semi);
        AutomationProperties.SetHeadingLevel(t, AutomationHeadingLevel.Level2);
        t.Margin = new Thickness(0, 12, 0, 2);
        Children.Add(t);
    }

    /// Something that is not a line, over or among them.
    public void Block(FrameworkElement e, double above = 10, double below = 6)
    {
        e.Margin = new Thickness(0, above, 0, below);
        Children.Add(e);
    }

    /// How something looks: a picture each (PictureChoice), its name for a screen reader alone.
    public void Pictures(string title, IReadOnlyCollection<(string value, string label, Func<bool, FrameworkElement> picture)> options, string value, Action<string> set)
    {
        var pictures = new PictureChoice(options, value, apart: true);
        pictures.Picked += set;
        var stop = new Border { Child = pictures, Background = Brushes.Transparent };
        AutomationProperties.SetName(stop, title);
        TutorialParts.TabStop(stop, Radii.Grown(pictures.CornerRadius, 2));
        TutorialParts.Keys(stop, () => set(pictures.Cycle()), enter: true);
        Arrows(stop, d => set(pictures.Step(d)));
        pictures.Margin = new Thickness(0);
        Block(stop);
    }

    /// A value along a slider. `set` hears each step of a drag.
    public void Level(string title, int value, int min, int max, int step, Func<int, string> say, Action<int> set)
    {
        int now = Math.Clamp(value, min, max), wide = Math.Max(1, max - min);
        int Share(int v) => (int)Math.Round((v - min) * 100.0 / wide);
        var slider = new WideSlider(Share(now)) { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Says = () => say(now) };
        AutomationProperties.SetName(slider, title);
        var words = Theme.T(say(now), Row.HomeRest, Theme.P.TextFaint, ellipsis: false);
        words.MinWidth = 44;
        words.TextAlignment = TextAlignment.Right;
        words.Margin = new Thickness(10, 0, 0, 0);
        var both = new DockPanel();
        DockPanel.SetDock(words, Dock.Right);
        both.Children.Add(words);
        both.Children.Add(slider);
        void To(int v)
        {
            v = Math.Clamp(v, min, max);
            if (v == now) return;
            now = v;
            words.Text = say(v);
            set(v);
        }
        slider.Moved += share => To(min + (int)Math.Round(share * wide / 100.0 / step) * step);
        var row = Line(title, null, both, wideControl: true);
        TutorialParts.TabStop(row, Ring);
        Arrows(row, d =>
        {
            To(now + d * step);
            slider.Value = Share(now);
        });
    }

    /// One of a few: side by side, or a list past `most`.
    public void Choice(string title, (string value, string label)[] options, string value, Action<string> set, int most = 4)
    {
        if (options.Length > most)
        {
            Menu(title, options, value, set);
            return;
        }
        var seg = new Segmented(options, value, form: SegmentedForm.Line);
        seg.Picked += set;
        var row = Line(title, null, seg);
        TutorialParts.TabStop(row, Ring);
        TutorialParts.Keys(row, () => set(seg.Cycle()), enter: true);
        Arrows(row, d => set(seg.Step(d)));
    }

    /// One of many, in a list that opens under it.
    public void Menu(string title, (string value, string label)[] options, string value, Action<string> set)
    {
        var list = new Dropdown(options.Select(o => (o.value, o.label, (string?)null)).ToArray(), value, onLine: true);
        list.Picked += set;
        lists.Add(list);
        var row = Line(title, null, list);
        TutorialParts.TabStop(row, Ring);
        TutorialParts.Keys(row, () => list.Open(), enter: true);
    }

    /// Colour dots.
    public void Dots(string title, IEnumerable<(string value, string name, Color colour)> options, string value, Action<string> set)
    {
        var dots = new Swatches(options, value, onLine: true);
        dots.Picked += set;
        var row = Line(title, null, dots);
        TutorialParts.TabStop(row, Ring);
        Arrows(row, d => set(dots.Step(d)));
    }

    /// On or off, `about` a word on what it does.
    public void Toggle(string title, string? about, bool value, Action<bool> set)
    {
        var sw = new Switch(value) { Cursor = Cursors.Hand };
        SmoothBorder? row = null;
        void Say() => AutomationProperties.SetItemStatus(row!, sw.On ? Tr("켜짐", "On") : Tr("꺼짐", "Off"));
        void Flip()
        {
            sw.On = !sw.On;
            Say();
            InvokeBorder.Toggled(row!, sw.On);
            set(sw.On);
        }
        row = Line(title, about, sw, press: Flip);
        ((InvokeBorder)row).IsOn = () => sw.On;
        row.Cursor = Cursors.Hand;
        Say();
        TutorialParts.Focusable(row, Flip, Ring, enter: true);
    }

    /// Keys that are on or off (what shows on the tray or the island).
    public void Keys(string? title, IEnumerable<(string label, char glyph, bool on, Action<bool> set)> keys)
    {
        if (title is not null) Heading(title);
        var wrap = new WrapPanel();
        foreach (var (label, glyph, on, set) in keys)
        {
            var key = new ToggleKey(label, on, glyph) { Margin = new Thickness(0, 0, 6, 6) };
            key.Changed += set;
            TutorialParts.TabStop(key, Radii.Grown(key.CornerRadius, 2));
            TutorialParts.Keys(key, key.Toggle, enter: true);
            wrap.Children.Add(key);
        }
        Block(wrap, 8, 4);
    }

    /// A sentence of help.
    public void Note(string text)
    {
        var t = Theme.T(Core.Hangul.KeepAll(text), Row.HomeRest, Theme.P.TextFaint, ellipsis: false);
        t.TextWrapping = TextWrapping.Wrap;
        Block(t, 8, 6);
    }

    /// A line whose control is a button.
    public void Button(string title, string? about, string label, Action click)
    {
        var b = ToolUi.TextButton(label, click);
        b.VerticalAlignment = VerticalAlignment.Center;
        var row = Line(title, about, b);
        TutorialParts.TabStop(row, Ring);
        TutorialParts.Keys(row, click, enter: true);
    }

    /// 세부 설정: the rest of this part's settings, on their page.
    public void More(string about, Action open)
    {
        string title = Tr("세부 설정", "Fine-tune");
        var (words, height) = SettingsView.TaskbarWords(title, null);
        var line = new Grid { MinHeight = height };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = Theme.Glyph(G.Sliders, 13, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(icon);
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        var arrow = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(arrow, 2);
        line.Children.Add(arrow);
        var row = Plane(line, open);
        row.Cursor = Cursors.Hand;
        row.ToolTip = about;
        AutomationProperties.SetName(row, title);
        TutorialParts.Focusable(row, open, Ring, enter: true);
        Children.Add(row);
    }

    private static CornerRadius Ring => Radii.Grown(Radii.Row, 1);

    /// `press`: what a click anywhere on the line does, for a line that is a button itself.
    private SmoothBorder Line(string title, string? about, FrameworkElement control, bool wideControl = false, Action? press = null)
    {
        var (words, height) = SettingsView.TaskbarWords(title, about);
        var line = new Grid { MinHeight = height };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = wideControl ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = wideControl ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        if (!wideControl) control.Margin = new Thickness(16, 0, 0, 0);
        line.Children.Add(words);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        line.Children.Add(control);
        var row = Plane(line, press);
        AutomationProperties.SetName(row, title);
        if (!string.IsNullOrEmpty(about)) AutomationProperties.SetHelpText(row, about);
        Children.Add(row);
        return row;
    }

    private static SmoothBorder Plane(UIElement child, Action? press)
    {
        var plane = press is null ? new SmoothBorder() : new InvokeBorder(press);
        plane.Child = child;
        plane.Background = Brushes.Transparent;
        plane.CornerRadius = Radii.Row;
        return plane;
    }

    private static void Arrows(FrameworkElement e, Action<int> step) => e.KeyDown += (_, k) =>
    {
        if (!e.IsKeyboardFocused || k.Key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return;
        step(k.Key == Key.Left ? -1 : 1);
        k.Handled = true;
    };
}
