using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A short menu of actions in a popup, drawn like a Dropdown's list (the AI chat window's ⋯ and right-click menus): at
/// the mouse or under an element. ↑↓ move, Enter runs, Esc or a click outside closes; the window passes its keys to
/// HandleKey while it is open. An item with an empty title is a dividing line.
internal sealed class PopupMenu
{
    /// From what width a title wraps.
    private const double TitleMost = 260;

    private readonly LightPopup popup;
    private readonly SmoothBorder card;
    private readonly StackPanel list = new();
    private readonly ScrollViewer scroller;
    private readonly List<(Row row, ActionItem item)> rows = new();
    private int sel = -1;

    public bool IsOpen => popup.IsOpen;

    public event Action? Closed;

    public PopupMenu()
    {
        scroller = PickerSpace.Scroller(list);
        card = MenuCard.Rows(scroller, minWidth: 220);
        popup = new LightPopup { Child = card };
        popup.Closed += (_, _) => Closed?.Invoke();
    }

    /// `under`: below that element, its right edges meeting; null: at the mouse. `title`: what the menu is of, or asks.
    public void Open(IReadOnlyList<ActionItem> items, FrameworkElement? under = null, string? title = null)
    {
        Fill(items, title);
        sel = -1;
        Paint();
        MenuCard.Open(card);
        popup.PlacementTarget = under;
        popup.Placement = under is null ? PlacementMode.MousePoint : PlacementMode.Bottom;
        MenuCard.Fit(card, scroller, double.PositiveInfinity, under);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        popup.HorizontalOffset = under is null ? -MenuCard.Room.Left : under.ActualWidth - MenuCard.Wide(card) + MenuCard.Room.Right;
        popup.VerticalOffset = under is null ? -MenuCard.Room.Top : 0;
        popup.IsOpen = true;
    }

    /// QA: the card with `items`, row `select` chosen, taken out of its popup (never opened on a screen) to be drawn
    /// where the caller puts it. The menu is used up by it.
    public SmoothBorder Sample(IReadOnlyList<ActionItem> items, int select, string? title = null)
    {
        Fill(items, title);
        sel = select;
        Paint();
        MenuCard.Open(card);
        popup.Child = null;
        return card;
    }

    private void Fill(IReadOnlyList<ActionItem> items, string? title)
    {
        list.Children.Clear();
        rows.Clear();
        if (title is not null)
        {
            var words = MenuLine.Section(Hangul.KeepAll(title));
            words.TextTrimming = TextTrimming.None;
            (words.TextWrapping, words.MaxWidth) = (TextWrapping.Wrap, TitleMost);
            words.HorizontalAlignment = HorizontalAlignment.Left;
            list.Children.Add(words);
        }
        bool icons = items.Any(i => i.Glyph != '\0');
        foreach (var item in items)
        {
            if (item.Title.Length == 0)
            {
                list.Children.Add(MenuLine.Rule());
                continue;
            }
            var r = MenuLine.Action(list, item, icons);
            var run = item;
            r.Clicked = () => Run(run);
            rows.Add((r, item));
            list.Children.Add(r);
        }
    }

    public void Close() => popup.IsOpen = false;

    private void Run(ActionItem item)
    {
        Close();
        item.Run();
    }

    private void Paint()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].row.Selected = i == sel;
        if (sel >= 0 && sel < rows.Count) rows[sel].row.BringIntoView();
    }

    /// Keys while the menu is open; everything else waits until it is closed.
    public bool HandleKey(Key key)
    {
        if (!IsOpen) return false;
        if (rows.Count == 0 && key is not (Key.Escape or Key.Tab)) return true;
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                sel = MenuSelection.Step(sel, rows.Count, key == Key.Down);
                Paint();
                break;
            case Key.Enter or Key.Space when sel >= 0:
                Run(rows[sel].item);
                break;
            case Key.Escape or Key.Tab:
                Close();
                break;
        }
        return true;
    }

    /// QA: the open menu as a PNG.
    public void Capture(string file) => Shots.Save(card, file);
}
