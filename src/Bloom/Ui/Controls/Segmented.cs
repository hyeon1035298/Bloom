using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A small segmented choice: the options in a row, the chosen one on a plain plane a step lighter than what is under it.
/// Its form says where it stands (SegmentedForm): in a faint well of its own on a card, page or settings line, bare in a
/// header or in the search line. Given a palette of its own (over a picture) it draws from that one whatever the theme: bare as
/// the names over a list (the mini player), else a size larger and with a plain raised fill, as the page's one control (the
/// tutorial's dark first page).
internal sealed class Segmented : SmoothBorder
{
    /// One look's sizes: the well's padding, the options' height, side padding, words and the room between two.
    private readonly record struct Measures(double Well, double Height, double Side, double Words, double Gap);

    private static readonly Measures InWell = new(2, 24, 10, 12, 2), InHeader = new(0, 22, 8, 12, 2), InBar = new(0, 28, 11, 13, 2), OverList = new(0, 30, 12, 13, 0), OnLine = new(3, 26, 13, 13, 2), AsChips = new(0, 28, 12, 13, 6), OwnPalette = new(3, 27, 12, 12.5, 0);

    private readonly List<(string value, SmoothBorder item, TextBlock text, FrameworkElement? icon)> items = new();
    private readonly Palette? look;
    private readonly SegmentedForm form;
    private readonly ChoicePlate plate = new();
    private SmoothBorder? chosen;
    private Brush ground = Brushes.Transparent;
    private bool travel;
    public string Value { get; private set; }
    public event Action<string>? Picked;

    public Segmented(IEnumerable<(string value, string label)> options, string value, Palette? look = null, SegmentedForm form = SegmentedForm.Well)
        : this(options.Select(o => (o.value, o.label, (FrameworkElement?)null)), value, look, form)
    {
    }

    /// `icon` sits before an option's label; `look` = a fixed palette to draw with in place of Theme.P.
    public Segmented(IEnumerable<(string value, string label, FrameworkElement? icon)> options, string value, Palette? look = null, SegmentedForm form = SegmentedForm.Well)
    {
        this.look = look;
        this.form = form;
        Value = value;
        // the fixed palette's well is its text's colour, thin: it lies on a picture, not on a card
        if (look is not null && Own) Background = new SolidColorBrush(Color.FromArgb(0x14, look.Text.Color.R, look.Text.Color.G, look.Text.Color.B));
        VerticalAlignment = VerticalAlignment.Center;
        // the names of a list's groups go on in a second line on a narrow launcher
        Panel sp = form is SegmentedForm.Tabs or SegmentedForm.Chips ? new WrapPanel() : new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (v, label, icon) in options)
        {
            var t = Theme.Label(label, 12, Theme.P.TextFaint, Theme.Medium, inBorder: true);
            if (t is InkText ink) ink.TieDown = true;
            FrameworkElement child = t;
            if (icon is not null)
            {
                icon.Width = icon.Height = IconSize;
                icon.Margin = new Thickness(0, 0, 6, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                var both = new StackPanel { Orientation = Orientation.Horizontal };
                both.Children.Add(icon);
                both.Children.Add(t);
                child = both;
            }
            string vv = v;
            Action pick = () => Pick(vv);
            var b = new InvokeBorder(pick) { Child = child, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, label);
            // a drawn mark takes the text colour of what it is in: the palette's, on every option (its opacity tells
            // the chosen one)
            if (icon is not null) TextElement.SetForeground(b, (look ?? Theme.P).Text);
            b.Background = Brushes.Transparent;
            b.TakePointer();
            items.Add((v, b, t, icon));
            sp.Children.Add(b);
        }
        Child = sp;
        Fit();
        Set(value);
    }

    private void Pick(string v)
    {
        Set(v);
        Picked?.Invoke(v);
    }

    private bool keyboard; // it takes the keyboard (TakeKeyboard)

    /// Makes the chosen option a Tab stop; Space and Enter pick it. A choice without a host that steps it
    /// (the unit beside a number, an icon picker) can take the arrows itself.
    public void TakeKeyboard(bool arrows = false)
    {
        keyboard = true;
        foreach (var (value, item, _, _) in items)
        {
            TutorialParts.TabStop(item, Radii.Grown(item.CornerRadius, 2));
            TutorialParts.Keys(item, () => Pick(value), enter: true);
            if (arrows) item.Tag = (Func<Key, bool>)Arrow; // a settings page asks before the key reaches the item
        }
        if (arrows) KeyDown += (_, e) => e.Handled = Arrow(e.Key);
        Set(Value);
    }

    private bool Arrow(Key key)
    {
        if (key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return false;
        PickBeside(key == Key.Left ? -1 : 1);
        return true;
    }

    /// Puts the keyboard on the chosen option.
    public bool FocusChosen() => items.Find(x => x.value == Value).item?.Focus() == true;

    private const double IconSize = 14;

    /// Whether it lies bare on what is under it: a form without a well.
    private bool Bare => form == SegmentedForm.Tabs || (look is null && form is SegmentedForm.Plain or SegmentedForm.Bar or SegmentedForm.Chips);

    /// Whether it is the one control of a page drawn from a palette of its own.
    private bool Own => look is not null && !Bare;

    private Palette P => look ?? Theme.P;

    /// The sizes of its form.
    private Measures Sizes => Own ? OwnPalette : form switch
    {
        SegmentedForm.Plain => InHeader,
        SegmentedForm.Bar => InBar,
        SegmentedForm.Tabs => OverList,
        SegmentedForm.Chips => AsChips,
        SegmentedForm.Line => OnLine,
        _ => InWell,
    };

    private bool Chips => look is null && form == SegmentedForm.Chips;

    /// Its well, its sizes and the weight of its words put on (not on a pick: on a chosen row the well has SelectedTone's
    /// colour).
    private void Fit()
    {
        if (look is null) Background = Bare ? null : Theme.P.SegWell;
        var m = Sizes;
        bool plain = Bare || m == OnLine;
        var corner = Radii.Control(m.Height);
        CornerRadius = Radii.Grown(corner, m.Well);
        Padding = new Thickness(m.Well);
        for (int i = 0; i < items.Count; i++)
        {
            var (_, item, text, _) = items[i];
            item.CornerRadius = corner;
            item.Height = m.Height;
            item.Padding = new Thickness(m.Side, 0, m.Side, 0);
            item.Margin = Chips ? new Thickness(0, 0, m.Gap, m.Gap) : new Thickness(i > 0 ? m.Gap : 0, 0, 0, 0);
            text.FontSize = m.Words;
            text.FontWeight = plain ? Theme.Regular : Theme.Medium;
        }
    }

    /// In a search bar, keep the leading options that fit. Only reserve the last button if some are hidden.
    public int FitBar(double room, double more)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        int count = 0;
        foreach (var (_, item, _, _) in items)
        {
            item.Visibility = Visibility.Visible;
            item.Measure(free);
            room -= item.DesiredSize.Width;
            if (room >= more) count++;
        }
        if (room >= 0) return items.Count;
        for (int i = count; i < items.Count; i++) items[i].item.Visibility = Visibility.Collapsed;
        return count;
    }

    /// The options share the width it is given (a switch across a column) instead of sitting at their own widths.
    public void Fill()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        if (Child is Panel was) was.Children.Clear();
        foreach (var (_, item, text, _) in items)
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(item);
        }
        Child = row;
    }

    /// The style changed while it is shown: the sizes, the well and the chosen option drawn again.
    public override void Restyle()
    {
        base.Restyle();
        Fit();
        Set(Value);
    }

    public void Set(string v)
    {
        bool changed = v != Value;
        Value = v;
        chosen = null;
        ground = Own ? P.Raised : P.ContrastTheme || Chips ? P.Main : Bare ? P.Selected : P.SegOn;
        foreach (var (value, item, text, icon) in items)
        {
            bool on = value == v;
            if (on) chosen = item;
            if (Chips) item.Background = on ? Brushes.Transparent : Theme.P.Btn;
            text.Foreground = !Own && on && (P.ContrastTheme || Chips) ? P.MainInk : on ? P.Text : form == SegmentedForm.Plain && !Own ? P.TextFaint : P.TextDim;
            if (icon is not null)
            {
                icon.Opacity = on || Theme.P.ContrastTheme ? 1 : 0.7;
                if (look is null) TextElement.SetForeground(item, on && Theme.P.ContrastTheme ? Theme.P.MainInk : Theme.P.Text);
            }
            AutomationProperties.SetItemStatus(item, on ? Tr("선택됨", "Selected") : "");
            if (keyboard) KeyboardNavigation.SetIsTabStop(item, on);
        }
        if (changed) travel = IsVisible && Motion.ByPointer;
        InvalidateVisual();
        if (keyboard && IsKeyboardFocusWithin) FocusChosen();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        plate.Draw(dc, this, chosen, ground, travel);
    }

    /// Arrows on the control itself, rather than a settings line that saves the new value on its own.
    public void PickBeside(int delta)
    {
        string before = Value;
        if (Step(delta) != before) Picked?.Invoke(Value);
    }

    public string Step(int delta)
    {
        int i = items.FindIndex(x => x.value == Value);
        int j = Math.Clamp(i + delta, 0, items.Count - 1);
        Set(items[j].value);
        return items[j].value;
    }

    /// The next option, back to the first after the last (Enter on the row).
    public string Cycle()
    {
        int i = items.FindIndex(x => x.value == Value);
        Set(items[(i + 1) % items.Count].value);
        return Value;
    }
}
