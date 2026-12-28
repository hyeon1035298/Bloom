using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shell;
using Bloom.Search;

namespace Bloom.Ui;

/// The head of a settings page, which stays over the page while it scrolls: its name, a short word on it, and at the
/// right the page's parts as a segmented choice, the part being read on (Mark); a click on one goes to it. In a window too
/// narrow for the parts they are a list to open instead, and what the page is about moves into the page (AboutShown).
/// A page under another has the way back before its name.
internal sealed class PageHead : Grid
{
    /// Its height, and how far in from the page's edges it starts and ends.
    private const double Tall = 58, Side = 32;

    /// The size of the name and of the word on it.
    private const double NameSize = 21, WordSize = 12.5;

    /// The least room between the name, the word on it and the parts.
    private const double WordGap = 14, PartGap = 24;

    private readonly StackPanel names = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private TextBlock? about;
    private Segmented? parts;
    private SmoothBorder? back;
    private double nameWide, aboutWide, partsWide, listWide;

    /// The parts as a list (null on a page with none): the page hands it the keys while it is open.
    public Dropdown? List { get; private set; }

    /// A part picked, by its title.
    public event Action<string>? Picked;

    /// What the page is about has room beside its name now; it changes with the window's width.
    public bool AboutShown { get; private set; } = true;
    public event Action? AboutMoved;

    public PageHead()
    {
        Children.Add(names);
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Fit();
        };
    }

    private void PlaceEnds() => Margin = new Thickness(Side, 0, Side, 0);

    /// The head of another page. `up`: the page it is under and what goes there. `sections`: its parts' titles and what
    /// each is called here; fewer than two are not shown. `mark`: the part being read. The keyboard, when the head has
    /// it, stays on the way back or on the parts; false: the new head has none of what it was on.
    public bool Show(string title, string word, (string name, Action go)? up, IReadOnlyList<(string title, string label)> sections, string? mark)
    {
        bool held = IsKeyboardFocusWithin, onBack = back is { IsKeyboardFocused: true };
        Height = Tall;
        PlaceEnds();
        back = null;
        names.Children.Clear();
        if (parts is not null) Children.Remove(parts);
        if (List is not null) Children.Remove(List);
        parts = null;
        List = null;
        about = null;
        if (up is { } parent) names.Children.Add(back = Back(parent.name, parent.go));
        names.Children.Add(Theme.T(title, NameSize, Theme.P.Text, Theme.Semi, ellipsis: false));
        nameWide = WidthOf(names);
        if (word.Length > 0)
        {
            about = Theme.T(word, WordSize, Theme.P.TextOnFrame, ellipsis: false);
            about.Margin = new Thickness(WordGap, 6, 0, 0); // on the name's baseline
            names.Children.Add(about);
            aboutWide = WidthOf(about);
        }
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
                e.HorizontalAlignment = HorizontalAlignment.Right;
                WindowChrome.SetIsHitTestVisibleInChrome(e, true); // the window may be dragged by this band
                Children.Add(e);
            }
            partsWide = WidthOf(parts);
            listWide = WidthOf(List);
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

    /// What the width has room for: the parts side by side or as a list, and the word on the page. The keyboard goes along
    /// from the one that leaves to the one that comes.
    private void Fit()
    {
        double room = ActualWidth > 0 ? ActualWidth : double.PositiveInfinity;
        double end = 0;
        if (parts is not null && List is not null)
        {
            bool wide = nameWide + PartGap + partsWide <= room, held = wide ? List.IsKeyboardFocused : parts.IsKeyboardFocusWithin;
            parts.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
            List.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
            if (held && wide) parts.FocusChosen();
            else if (held) List.Focus();
            end = PartGap + (wide ? partsWide : listWide);
        }
        bool shown = about is null || nameWide + aboutWide + end <= room;
        if (about is not null) about.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (shown == AboutShown) return;
        AboutShown = shown;
        AboutMoved?.Invoke();
    }

    /// ← before the name of a page under another.
    private static SmoothBorder Back(string name, Action go)
    {
        const double size = 30;
        var arrow = Theme.Glyph(G.Back, 12, Theme.P.TextDim);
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
