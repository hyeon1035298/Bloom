using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using Bloom.Core;

namespace Bloom.Ui;

/// The open page's title, with a word under it while the filter counts what it found. Its parts share the title line when
/// they fit, otherwise one list takes their place. A child page keeps the way back before its name.
internal sealed class PageHead : Grid
{
    private const double NameSize = 24, WordSize = 13, PartGap = 16, WordGap = 12;
    private readonly DockPanel names = new() { VerticalAlignment = VerticalAlignment.Center };
    private TextBlock? name, about;
    private Segmented? parts;
    private SmoothBorder? back;
    private double nameWide, partsWide;
    private bool compact;

    /// The parts as a list (null on a page with none): the page hands it the keys while it is open.
    public Dropdown? List { get; private set; }

    /// A part picked, by its title.
    public event Action<string>? Picked;

    public void Compact(bool value)
    {
        compact = value;
        if (name is null) return;
        SetNameSize();
        Fit();
    }

    public PageHead()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(names);
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Fit();
        };
    }

    private void SetNameSize()
    {
        if (name is null) return;
        name.FontSize = compact ? 16 : NameSize;
        name.MinHeight = compact ? 26 : 32;
        nameWide = WidthOf(names);
    }

    /// The head of another page. `up`: the page it is under and what goes there. `sections`: its parts' titles and what
    /// each is called here; fewer than two are not shown. `mark`: the part being read. The keyboard, when the head has
    /// it, stays on the way back or on the parts; false: the new head has none of what it was on.
    public bool Show(string title, string word, (string name, Action go)? up, IReadOnlyList<(string title, string label)> sections, string? mark)
    {
        bool held = IsKeyboardFocusWithin, onBack = back is { IsKeyboardFocused: true };
        if (about is not null) Children.Remove(about);
        back = null;
        names.Children.Clear();
        if (parts is not null) Children.Remove(parts);
        if (List is not null) Children.Remove(List);
        parts = null;
        List = null;
        about = null;
        if (up is { } parent) names.Children.Add(back = Back(parent.name, parent.go));
        name = Theme.Label(title, NameSize, Theme.P.Text, Theme.Semi, ellipsis: true);
        name.ToolTip = title;
        AutomationProperties.SetHelpText(name, word);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        names.Children.Add(name);
        if (word.Length > 0)
        {
            about = Theme.T(Hangul.KeepAll(word), WordSize, Theme.P.TextDim, ellipsis: false);
            about.LineHeight = 20;
            about.TextWrapping = TextWrapping.Wrap;
            about.Margin = new Thickness(0, 4, 0, 0);
            SetRow(about, 1);
            SetColumnSpan(about, 2);
            Children.Add(about);
        }
        SetNameSize();
        if (sections.Count > 1)
        {
            string at = mark ?? sections[0].title;
            parts = new Segmented(sections, at, form: SegmentedForm.Line);
            List = new Dropdown(sections.Select(s => (s.title, s.label, (string?)null)).ToArray(), at, onLine: true);
            parts.Picked += t => Picked?.Invoke(t);
            List.Picked += t => Picked?.Invoke(t);
            parts.TakeKeyboard();
            List.TakeKeyboard();
            foreach (FrameworkElement e in new FrameworkElement[] { parts, List })
            {
                SetColumn(e, 1);
                e.Margin = new Thickness(PartGap, 0, 0, 0);
                e.HorizontalAlignment = HorizontalAlignment.Right;
                WindowChrome.SetIsHitTestVisibleInChrome(e, true); // the window may be dragged by this band
                Children.Add(e);
            }
            partsWide = WidthOf(parts);
            List.Named = title;
        }
        Fit();
        if (!held) return true;
        return onBack ? back?.Focus() == true : parts is { Visibility: Visibility.Visible } ? parts.FocusChosen() : List?.Focus() == true;
    }

    /// ← → while the keyboard is on the head: the part before or after. True on the way back too: they are never the
    /// chosen line's from up here.
    public bool HandleKey(Key key)
    {
        if (!IsKeyboardFocusWithin || key is not (Key.Left or Key.Right)) return false;
        int by = key == Key.Right ? 1 : -1;
        if (parts is { IsKeyboardFocusWithin: true }) Picked?.Invoke(parts.Step(by));
        else if (List is { IsKeyboardFocused: true }) Picked?.Invoke(List.Step(by));
        return true;
    }

    /// The part being read, on the parts and on their list: a part picked on one of the two is not on the other yet.
    public void Mark(string title)
    {
        if (parts is not null && parts.Value != title) parts.Set(title);
        if (List is not null && List.Value != title) List.Set(title);
    }

    /// The part marked now, or null.
    public string? Marked => parts?.Value;

    private static double WidthOf(UIElement e)
    {
        e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return e.DesiredSize.Width;
    }

    /// A resize transfers keyboard focus with the part that is being read.
    private void Fit()
    {
        if (parts is null || List is null) return;
        double room = ActualWidth > 0 ? ActualWidth : double.PositiveInfinity;
        bool wide = nameWide + partsWide <= room;
        bool held = wide ? List.IsKeyboardFocused : parts.IsKeyboardFocusWithin;
        if (wide) List.Close();
        parts.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
        if (held && wide) parts.FocusChosen();
        else if (held) List.Focus();
    }

    /// ← before the name of a page under another.
    private static SmoothBorder Back(string name, Action go)
    {
        const double size = 30;
        var arrow = BackArrow.Make();
        arrow.HorizontalAlignment = HorizontalAlignment.Center;
        arrow.VerticalAlignment = VerticalAlignment.Center;
        var b = new InvokeBorder(go)
        {
            Width = size,
            Height = size,
            CornerRadius = Radii.Control(size),
            Background = Theme.P.Tile,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, WordGap, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = name,
            Child = arrow,
        };
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.MouseEnter += (_, _) => b.Background = Theme.P.BtnHover;
        b.MouseLeave += (_, _) => b.Background = Theme.P.Tile;
        AutomationProperties.SetName(b, Tr("이전", "Back")); // its tooltip says where to
        TutorialParts.Focusable(b, go, Radii.Grown(b.CornerRadius, 2), enter: true);
        return b;
    }
}
