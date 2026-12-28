using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// A value with a ▾ that opens its options in a list below it (for
/// more options than a segmented choice holds). Click or Enter opens; in the list ↑↓ move, Enter
/// picks, Esc closes; ←→ on the closed control step through the values.
internal sealed class Dropdown : SmoothBorder
{
    private readonly (string value, string label, string? sub)[] options;
    private readonly TextBlock text;
    private LightPopup? popup;
    private readonly List<Row> rows = new();
    private int sel;

    public string Value { get; private set; }
    public event Action<string>? Picked;
    public bool IsOpen => popup is { IsOpen: true };

    /// The height of one on a settings line.
    private const double LineHeight = 32;

    /// `onLine`: on a line of the settings or beside a settings page's name: a flat tile, a size larger, as the segmented
    /// choice there (SegmentedForm.Line).
    public Dropdown((string value, string label, string? sub)[] options, string value, bool onLine = false)
    {
        this.options = options;
        Value = value;
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        text = Theme.Label(LabelOf(value), onLine ? 13 : 12, Theme.P.Text, inBorder: true);
        sp.Children.Add(text);
        var chevron = Theme.Glyph('\uE70D', 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(onLine ? 10 : 9, 1, 0, 0);
        sp.Children.Add(chevron);
        Child = sp;
        if (onLine)
        {
            Height = LineHeight;
            Role = () => Radii.Control(LineHeight);
            Padding = new Thickness(12, 0, 12, 0);
            Background = Theme.P.Tile;
        }
        else
        {
            Role = () => Radii.Control(32);
            Background = Theme.P.Well;
            BorderBrush = Theme.P.Line;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(11, 3, 9, 4);
        }
        ButtonPress.On(this, over =>
        {
            if (over) Background = Theme.P.BtnHover;
            else if (onLine) Rest();
            else Background = Theme.P.Well;
        }).Click = () =>
        {
            if (IsOpen) Close();
            else Open();
        };
        AutomationProperties.SetName(this, text.Text);
    }

    /// The tile with the pointer off it.
    private void Rest()
    {
        Background = Theme.P.Tile;
        SelectedTone.Rested(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Dropdown list) : InvokeBorder.Peer(list, list.Open), IExpandCollapseProvider, IValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ComboBox;

        protected override string GetClassNameCore() => "ComboBox";

        public override object? GetPattern(PatternInterface pattern) =>
            pattern is PatternInterface.ExpandCollapse or PatternInterface.Value ? this : base.GetPattern(pattern);

        public ExpandCollapseState ExpandCollapseState => ((Dropdown)Owner).IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand() => Invoke();

        public void Collapse()
        {
            if (!Owner.IsEnabled) throw new ElementNotEnabledException();
            ((Dropdown)Owner).Close();
        }

        public bool IsReadOnly => true;

        public string Value => ((Dropdown)Owner).text.Text;

        public void SetValue(string value) => throw new InvalidOperationException();
    }

    private void Expanded(bool open)
    {
        if (UIElementAutomationPeer.FromElement(this) is Peer peer)
            peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
                open ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded, peer.ExpandCollapseState);
    }

    /// Makes it a Tab stop; Space and Enter open the list. (On a settings line the line has the keys.)
    public void TakeKeyboard()
    {
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, Open, enter: true);
    }

    private string LabelOf(string v) => Array.Find(options, o => o.value == v).label ?? v;

    /// A list taller than this scrolls.
    private const double ListMost = 360;

    /// The list on its own for a picture, or inside the popup.
    internal SmoothBorder Choices()
    {
        var list = new StackPanel();
        rows.Clear();
        foreach (var (v, label, sub) in options)
        {
            var r = MenuLine.Make(list, label, sub, check: v == Value);
            string vv = v;
            r.Clicked = () => Pick(vv);
            rows.Add(r);
            list.Children.Add(r);
        }
        sel = Math.Max(0, Array.FindIndex(options, o => o.value == Value));
        var sv = new ScrollViewer { Content = list, MaxHeight = ListMost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        if (sel < rows.Count) rows[sel].Selected = true;
        return MenuCard.Rows(sv, minWidth: 280);
    }

    public void Open()
    {
        if (IsOpen) return;
        var card = Choices();
        popup = new LightPopup { Child = card, PlacementTarget = this, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        popup.Closed += (sender, _) =>
        {
            if (sender != popup) return; // this list might already have been reopened
            // A ScrollViewer's automation peer can keep even removed rows. Let the whole popup go.
            popup = null;
            rows.Clear();
            Expanded(false);
        };
        // the list's right edge under the control's right edge
        MenuCard.Open(card);
        MenuCard.Fit(card, (ScrollViewer)card.Child, ListMost, this);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        popup.HorizontalOffset = ActualWidth - MenuCard.Wide(card) + MenuCard.Room.Right;
        popup.IsOpen = true;
        Expanded(true);
        Paint();
        Dispatcher.BeginInvoke(Paint, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void Close()
    {
        if (popup is { } shown) shown.IsOpen = false;
    }

    private void Paint()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Selected = i == sel;
        if (sel >= 0 && sel < rows.Count) rows[sel].BringIntoView();
    }

    private void Pick(string v)
    {
        Close();
        Set(v);
        Picked?.Invoke(v);
    }

    public void Set(string v)
    {
        string was = text.Text;
        Value = v;
        text.Text = LabelOf(v);
        Announce();
        if (was != text.Text && UIElementAutomationPeer.FromElement(this) is Peer peer)
            peer.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, was, text.Text);
    }

    private string? named;

    /// What it chooses, for one that stands by itself: a screen reader then hears it before the value.
    public string? Named
    {
        get => named;
        set
        {
            named = value;
            Announce();
        }
    }

    private void Announce() => AutomationProperties.SetName(this, named is null ? text.Text : named + ", " + text.Text);

    public string Step(int delta)
    {
        if (options.Length == 0) return Value;
        int i = Array.FindIndex(options, o => o.value == Value);
        Set(options[Math.Clamp(i + delta, 0, options.Length - 1)].value);
        return Value;
    }

    /// Keys while the list is open.
    public bool HandleKey(Key key)
    {
        if (!IsOpen) return false;
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                sel = MenuSelection.Step(sel, rows.Count, key == Key.Down);
                Paint();
                return true;
            case Key.Space:
            case Key.Enter:
                if (sel >= 0 && sel < options.Length) Pick(options[sel].value);
                return true;
            case Key.Escape:
                Close();
                return true;
            case Key.Tab:
                Close();
                return false;
        }
        return true; // everything else waits until the list is closed
    }
}
