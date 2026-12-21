using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// A value with a ▾ that opens its options in a list below it (for
/// more options than a segmented choice holds). Click or Enter opens; in the list ↑↓ move, Enter
/// picks, Esc closes; ←→ on the closed control step through the values.
internal sealed class Dropdown : SmoothBorder
{
    private readonly (string value, string label, string? sub)[] options;
    private readonly TextBlock text;
    private System.Windows.Controls.Primitives.Popup? popup;
    private long closedAt;
    private readonly List<Row> rows = new();
    private readonly PointerGate pointer = new();
    private int sel;

    public string Value { get; private set; }
    public event Action<string>? Picked;
    public Action<Dropdown>? OpenPicker { get; init; }
    public bool IsOpen => popup is { IsOpen: true };

    public Dropdown((string value, string label, string? sub)[] options, string value)
    {
        this.options = options;
        Value = value;
        CornerRadius = Radii.Control(10);
        Background = Theme.P.Well;
        BorderBrush = Theme.P.Line;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(11, 3, 9, 4);
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        text = Theme.Label(LabelOf(value), 12, Theme.P.Text, Theme.Medium, inBorder: true);
        sp.Children.Add(text);
        var chevron = Theme.Glyph('\uE70D', 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(9, 1, 0, 0);
        sp.Children.Add(chevron);
        Child = sp;
        // a click on the control while the list is open closes the list on its way in; don't reopen it
        MouseLeftButtonUp += (_, e) =>
        {
            if (IsOpen) Close();
            else if (Environment.TickCount64 - closedAt > 250) Open();
            e.Handled = true;
        };
    }

    private string LabelOf(string v) => Array.Find(options, o => o.value == v).label ?? v;

    public void Open()
    {
        if (OpenPicker is { } pick) { pick(this); return; }
        if (IsOpen) return;
        var list = new StackPanel();
        rows.Clear();
        foreach (var (v, label, sub) in options)
        {
            var r = new Row(null, sub is null ? 34 : 46) { Margin = new Thickness(MenuCard.Inset, 0, MenuCard.Inset, 0) };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Theme.T(label, 13, Theme.P.Text, Theme.Medium));
            if (sub is not null)
            {
                var s = Theme.T(sub, 11.5, Theme.P.TextFaint);
                s.Margin = new Thickness(0, 2, 0, 0);
                words.Children.Add(s);
            }
            r.Add(words, new GridLength(1, GridUnitType.Star));
            var check = Theme.Glyph(G.Check, 12, Theme.P.Accent);
            check.Margin = new Thickness(14, 0, 0, 0);
            check.Visibility = v == Value ? Visibility.Visible : Visibility.Hidden;
            r.Add(check, GridLength.Auto);
            string vv = v;
            r.Clicked = () => Pick(vv);
            int at = rows.Count;
            r.MouseEnter += (_, _) => Point(at);
            rows.Add(r);
            list.Children.Add(r);
        }
        sel = Math.Max(0, Array.FindIndex(options, o => o.value == Value));
        var sv = new ScrollViewer { Content = list, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        var card = MenuCard.Rows(sv, minWidth: 280);
        popup = new System.Windows.Controls.Primitives.Popup
        {
            Child = card,
            AllowsTransparency = true,
            StaysOpen = false,
            PlacementTarget = this,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.None,
        };
        popup.Closed += (sender, _) =>
        {
            if (sender != popup) return; // this list might already have been reopened
            closedAt = Environment.TickCount64;
            // A ScrollViewer's automation peer can keep even removed rows. Let the whole popup go.
            popup = null;
            rows.Clear();
        };
        // the list's right edge under the control's right edge
        MenuCard.Open(card);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        popup.HorizontalOffset = ActualWidth - MenuCard.Wide(card) + MenuCard.Room.Right;
        pointer.Reset();
        popup.IsOpen = true;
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

    /// 이슬: the row under the pointer is the chosen one, filled (as ↑↓ choose); the default style lights it alone.
    private void Point(int i)
    {
        if (!UiStyle.Dew || i == sel || !pointer.Moved) return;
        sel = i;
        for (int k = 0; k < rows.Count; k++) rows[k].Selected = k == sel;
    }

    private void Pick(string v)
    {
        Close();
        Set(v);
        Picked?.Invoke(v);
    }

    public void Set(string v)
    {
        Value = v;
        text.Text = LabelOf(v);
    }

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
            case Key.Enter:
                if (sel >= 0 && sel < options.Length) Pick(options[sel].value);
                return true;
            case Key.Escape:
                Close();
                return true;
        }
        return true; // everything else waits until the list is closed
    }
}
