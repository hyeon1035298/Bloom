using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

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
    private readonly LightPopup popup;
    private readonly SmoothBorder card;
    private readonly StackPanel list = new();
    private readonly ScrollViewer scroller;
    private readonly List<(Row row, PickerItem item)> rows = new();
    private int sel = -1;
    private bool navigated;

    public bool IsOpen => popup.IsOpen;
    internal bool CanRefresh => IsOpen && !navigated && !card.IsMouseOver;

    public event Action? Closed;

    public PickerMenu(double width, bool hideFromCapture = false)
    {
        scroller = PickerSpace.Scroller(list);
        scroller.MaxHeight = PickerSpace.MenuLimit;
        card = MenuCard.Rows(scroller, width: width);
        popup = new LightPopup { Child = card };
        // A translation menu is a separate window, but must stay out of live readings too.
        if (hideFromCapture)
            popup.Opened += (_, _) =>
            {
                if (PresentationSource.FromVisual(card) is System.Windows.Interop.HwndSource src)
                    Native.Win32.HideFromCapture(src.Handle);
            };
        popup.Closed += (_, _) => Closed?.Invoke();
    }

    private void Fill(IReadOnlyList<PickerItem> items, FrameworkElement? foot)
    {
        navigated = false;
        list.Children.Clear();
        rows.Clear();
        foreach (var item in items)
        {
            if (item.IsLine)
            {
                list.Children.Add(MenuLine.Rule());
                continue;
            }
            if (item.IsSection)
            {
                list.Children.Add(MenuLine.Section(item.Title));
                continue;
            }
            var r = MenuLine.Make(list, item.Title, item.Sub, item.Lead?.Invoke(), item.Tail?.Invoke(), item.Checked);
            if (item.Dim) r.Opacity = 0.55;
            var run = item;
            r.Clicked = () => Pick(run);
            rows.Add((r, item));
            list.Children.Add(r);
        }
        if (foot is not null)
        {
            list.Children.Add(MenuLine.Rule());
            list.Children.Add(foot);
        }
        sel = rows.FindIndex(x => x.item.Checked);
        Paint();
        if (!IsOpen) MenuCard.Open(card);
    }

    /// QA: the list alone, without an open popup.
    internal SmoothBorder Sample(IReadOnlyList<PickerItem> items)
    {
        Fill(items, null);
        popup.Child = null;
        return card;
    }

    /// `above`: its bottom on the element's top (the account chip at the window's foot); else under it. Left edges meet.
    /// A null `anchor` opens it at the mouse (a right-click menu's next step), `above` unused.
    public void Open(IReadOnlyList<PickerItem> items, FrameworkElement? anchor, bool above, FrameworkElement? foot = null)
    {
        Fill(items, foot);
        MenuCard.Fit(card, scroller, PickerSpace.MenuLimit, anchor);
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

    /// Keys while it is open; everything else waits until it is closed.
    public bool HandleKey(Key key)
    {
        if (!IsOpen) return false;
        if (rows.Count == 0 && key is not (Key.Escape or Key.Tab)) return true;
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                navigated = true;
                sel = MenuSelection.Step(sel, rows.Count, key == Key.Down);
                Paint();
                break;
            case Key.Enter or Key.Space when sel >= 0:
                Pick(rows[sel].item);
                break;
            case Key.Escape or Key.Tab:
                Close();
                break;
        }
        return true;
    }

    /// QA: the open list as a PNG.
    public void Capture(string file) => Shots.Save(card, file);

    /// A number at a row's end, as the account list shows what is left ("62%").
    public static TextBlock Number(string text) => PickerSpace.Note(text);

    /// The faint square in front of a row: a logo file (an account's, UsageIcons.Shown), or the name's first letters
    /// (omp, an API provider).
    public static FrameworkElement Mark(string? logo, string name, double size = 28)
    {
        FrameworkElement inner = UsageLogo.Of(logo, Math.Round(size * 0.52))
            ?? Theme.T(name.Length <= 3 ? name : name[..1].ToUpperInvariant(), 11, Theme.P.TextDim, Theme.Semi, false);
        inner.HorizontalAlignment = HorizontalAlignment.Center;
        inner.VerticalAlignment = VerticalAlignment.Center;
        return new SmoothBorder { Width = size, Height = size, Role = () => Radii.Seat(size), Background = Theme.P.Key, Child = inner };
    }
}
