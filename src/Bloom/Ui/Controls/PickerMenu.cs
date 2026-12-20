using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// One line of a PickerMenu: a section title (Section), a dividing line (Line), or a row to pick with its own words,
/// the line under them, what goes in front (a logo) and at the end (a number), a ✓ when it is the current one, faint
/// when it can't be used now (it still runs: it may say why or lead to where it is fixed).
internal sealed record PickerItem(string Title, string? Sub = null, Func<FrameworkElement>? Lead = null, Func<FrameworkElement>? Tail = null, bool Checked = false, bool Dim = false, Action? Run = null)
{
    public bool IsSection { get; private init; }
    public bool IsLine { get; private init; }

    public static PickerItem Section(string title) => new(title) { IsSection = true };

    public static readonly PickerItem Line = new("") { IsLine = true };
}

/// A list to pick from in a popup, drawn like the Dropdown's (the AI chat window's account chip and model chips): in
/// sections, above or below the element it belongs to, with an optional last line of its own (FootOf). ↑↓ move over
/// the rows, Enter picks, Esc or a click outside closes; the window passes its keys to HandleKey while it is open.
internal sealed class PickerMenu
{
    private readonly Popup popup;
    private readonly SmoothBorder card;
    private readonly StackPanel list = new();
    private readonly List<(Row row, PickerItem item)> rows = new();
    private readonly PointerGate pointer = new();
    private int sel = -1;
    private bool navigated;

    public bool IsOpen => popup.IsOpen;
    internal bool CanRefresh => IsOpen && !navigated && !card.IsMouseOver;

    public event Action? Closed;

    public PickerMenu(double width)
    {
        var sv = new ScrollViewer { Content = list, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        card = MenuCard.Rows(sv, width: width);
        popup = new Popup { Child = card, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.None };
        popup.Closed += (_, _) => Closed?.Invoke();
    }

    /// `above`: its bottom on the element's top (the account chip at the window's foot); else under it. Left edges meet.
    /// A null `anchor` opens it at the mouse (a right-click menu's next step), `above` unused.
    public void Open(IReadOnlyList<PickerItem> items, FrameworkElement? anchor, bool above, FrameworkElement? foot = null)
    {
        navigated = false;
        list.Children.Clear();
        rows.Clear();
        foreach (var item in items)
        {
            if (item.IsLine)
            {
                list.Children.Add(new SmoothBorder { Height = 1, Background = Theme.P.Line, Margin = new Thickness(12, 5, 12, 5) });
                continue;
            }
            if (item.IsSection)
            {
                var head = Theme.T(item.Title, 11, Theme.P.TextFaint, Theme.Semi, false);
                head.Margin = new Thickness(16, list.Children.Count == 0 ? 4 : 10, 16, 4);
                list.Children.Add(head);
                continue;
            }
            var r = new Row(null, item.Sub is null ? 36 : 46) { Margin = new Thickness(MenuCard.Inset, 0, MenuCard.Inset, 0), Opacity = item.Dim ? 0.55 : 1 };
            var check = Theme.Glyph(G.Check, 11, Theme.P.Text);
            check.Width = 14;
            check.VerticalAlignment = VerticalAlignment.Center;
            check.Margin = new Thickness(0, 0, 8, 0);
            check.Visibility = item.Checked ? Visibility.Visible : Visibility.Hidden;
            r.Add(check, GridLength.Auto);
            if (item.Lead?.Invoke() is { } lead)
            {
                lead.Margin = new Thickness(0, 0, 10, 0);
                lead.VerticalAlignment = VerticalAlignment.Center;
                r.Add(lead, GridLength.Auto);
            }
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Theme.T(item.Title, 13, Theme.P.Text, Theme.Medium));
            if (item.Sub is { Length: > 0 } sub)
            {
                var s = Theme.T(sub, 11, Theme.P.TextFaint);
                s.Margin = new Thickness(0, 2, 0, 0);
                words.Children.Add(s);
            }
            r.Add(words, new GridLength(1, GridUnitType.Star));
            if (item.Tail?.Invoke() is { } tail)
            {
                tail.Margin = new Thickness(12, 0, 4, 0);
                tail.VerticalAlignment = VerticalAlignment.Center;
                r.Add(tail, GridLength.Auto);
            }
            var run = item;
            r.Clicked = () => Pick(run);
            int at = rows.Count;
            r.MouseEnter += (_, _) => Point(at);
            rows.Add((r, item));
            list.Children.Add(r);
        }
        if (foot is not null)
        {
            list.Children.Add(new SmoothBorder { Height = 1, Background = Theme.P.Line, Margin = new Thickness(12, 5, 12, 3) });
            list.Children.Add(foot);
        }
        sel = rows.FindIndex(x => x.item.Checked);
        Paint();
        if (!IsOpen) MenuCard.Open(card);
        pointer.Reset();
        popup.PlacementTarget = anchor;
        popup.HorizontalOffset = -MenuCard.Room.Left;
        if (anchor is null)
        {
            popup.Placement = PlacementMode.MousePoint;
            popup.VerticalOffset = -MenuCard.Room.Top;
        }
        else
        {
            popup.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
            popup.VerticalOffset = above ? MenuCard.Room.Bottom - 4 : -MenuCard.Room.Top + 4;
        }
        popup.IsOpen = true;
    }

    public void Close() => popup.IsOpen = false;

    private void Pick(PickerItem item)
    {
        Close();
        item.Run?.Invoke();
    }

    private void Paint()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].row.Selected = i == sel;
        if (sel >= 0 && sel < rows.Count) rows[sel].row.BringIntoView();
    }

    /// 이슬: the row under the pointer is the chosen one, filled (as ↑↓ choose); the default style lights it alone.
    /// Not scrolled to: it is under the pointer already.
    private void Point(int i)
    {
        if (!UiStyle.Dew || i == sel || !pointer.Moved) return;
        navigated = true;
        sel = i;
        for (int k = 0; k < rows.Count; k++) rows[k].row.Selected = k == sel;
    }

    /// Keys while it is open; everything else waits until it is closed.
    public bool HandleKey(Key key)
    {
        if (!IsOpen || rows.Count == 0) return false;
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                navigated = true;
                sel = MenuSelection.Step(sel, rows.Count, key == Key.Down);
                Paint();
                break;
            case Key.Enter when sel >= 0:
                Pick(rows[sel].item);
                break;
            case Key.Escape:
                Close();
                break;
        }
        return true;
    }

    /// QA: the open list as a PNG.
    public void Capture(string file) => Shots.Save(card, file);

    /// A number at a row's end, as the account list shows what is left ("62%").
    public static TextBlock Number(string text) => Theme.T(text, 12, Theme.P.TextDim, Theme.Semi, false);

    /// The faint square in front of a row: a logo file (an account's, UsageIcons.Shown), or the name's first letters
    /// (omp, an API provider).
    public static FrameworkElement Mark(string? logo, string name, double size = 28)
    {
        FrameworkElement inner = UsageLogo.Of(logo, Math.Round(size * 0.52))
            ?? Theme.T(name.Length <= 3 ? name : name[..1].ToUpperInvariant(), 11, Theme.P.TextDim, Theme.Semi, false);
        inner.HorizontalAlignment = HorizontalAlignment.Center;
        inner.VerticalAlignment = VerticalAlignment.Center;
        return new SmoothBorder { Width = size, Height = size, CornerRadius = new CornerRadius(8), Background = Theme.P.Key, Child = inner };
    }
}
