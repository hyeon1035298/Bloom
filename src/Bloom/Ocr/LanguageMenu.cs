using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The list the translation window's two language chips open (읽을 언어, 번역할 언어): a search line with the keyboard in
/// it, then 자동 and the languages the OCR reads, the current one ✓. Typing keeps the languages whose name, English name
/// or tag match, with the current one still under the list's title; ↑↓ move, Enter picks, Esc or a click outside closes.
/// Drawn like the other menus (PickerMenu), and left out of screen captures like the window it belongs to.
internal sealed class LanguageMenu
{
    private const double Width = 240;

    /// Room for 자동 and every language under the title without a scroll bar (a longer list scrolls).
    private const double ListHeight = 400;

    private readonly Popup popup;
    private readonly SmoothBorder card;
    private readonly TextBox search;
    private readonly TextBlock hint;
    private readonly StackPanel list = new();
    private readonly List<(Row row, OcrLanguage lang)> rows = new();
    private readonly PointerGate pointer = new();
    private string title = "", current = OcrLanguages.Auto;
    private string? autoNote;
    private Action<string>? picked;
    private int sel = -1;

    public bool IsOpen => popup.IsOpen;

    public event Action? Closed;

    public LanguageMenu()
    {
        search = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 12.5,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        hint = Theme.T(Tr("언어 검색", "Search languages"), 12.5, Theme.P.TextFaint, Theme.Regular, false);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        var field = new Grid();
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var glass = Theme.Glyph(G.Search, 11, Theme.P.TextFaint);
        glass.VerticalAlignment = VerticalAlignment.Center;
        glass.Margin = new Thickness(0, 0, 8, 0);
        field.Children.Add(glass);
        var words = new Grid();
        words.Children.Add(hint);
        words.Children.Add(search);
        Grid.SetColumn(words, 1);
        field.Children.Add(words);
        var well = new SmoothBorder
        {
            Background = Theme.P.Well,
            BorderBrush = Theme.P.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(7),
            Padding = new Thickness(10, 6, 10, 7),
            Margin = new Thickness(MenuCard.Inset, 0, MenuCard.Inset, 6),
            Cursor = Cursors.IBeam,
            Child = field,
        };
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        search.PreviewKeyDown += (_, e) => e.Handled = HandleKey(e.Key);
        var sv = new ScrollViewer { Content = list, MaxHeight = ListHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Template = Launcher.ThinScroll() };
        var stack = new StackPanel();
        stack.Children.Add(well);
        stack.Children.Add(sv);
        card = MenuCard.Rows(stack, width: Width);
        popup = new Popup { Child = card, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.None };
        popup.Opened += (_, _) =>
        {
            // the popup is a window of its own: out of captures too, and the keyboard in its search line
            if (PresentationSource.FromVisual(card) is HwndSource src) Win32.HideFromCapture(src.Handle);
            card.Dispatcher.BeginInvoke(() => Keyboard.Focus(search), DispatcherPriority.Input);
        };
        popup.Closed += (_, _) => Closed?.Invoke();
    }

    /// 자동 as a choice of the list (OcrLanguages.All leaves it out).
    private static OcrLanguage Auto => new(OcrLanguages.Auto, Tr("자동", "Auto"), "Auto", "");

    /// 자동 and the languages, kept to those that match `query` (a part of the name in the UI's language or in English,
    /// or the start of the tag; case ignored); all of them for an empty query.
    public static List<OcrLanguage> Matches(string query)
    {
        var all = new[] { Auto }.Concat(OcrLanguages.All);
        string q = query.Trim();
        if (q.Length == 0) return all.ToList();
        return all.Where(l => l.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || l.English.Contains(q, StringComparison.OrdinalIgnoreCase)
            || l.Tag.StartsWith(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// Under `anchor`, left edges meeting: `title` over the list, `current` (a tag or "auto") ✓, `autoNote` at the end of
    /// 자동's row; `pick` gets the tag picked.
    public void Open(FrameworkElement anchor, string title, string current, string? autoNote, Action<string> pick)
    {
        Set(title, current, autoNote, pick, "");
        pointer.Reset();
        popup.PlacementTarget = anchor;
        popup.Placement = PlacementMode.Bottom;
        popup.HorizontalOffset = -MenuCard.Room.Left;
        popup.VerticalOffset = -MenuCard.Room.Top + 4;
        popup.IsOpen = true;
    }

    public void Close() => popup.IsOpen = false;

    private void Set(string title, string current, string? autoNote, Action<string>? pick, string query)
    {
        this.title = title;
        this.current = current;
        this.autoNote = autoNote;
        picked = pick;
        search.Text = query;
        Fill(); // again when the text was already the query (no change, no TextChanged)
        MenuCard.Open(card);
    }

    /// The rows for what is typed, the first match chosen (the current one while nothing is typed).
    private void Fill()
    {
        list.Children.Clear();
        rows.Clear();
        var found = Matches(search.Text);
        bool typed = search.Text.Trim().Length > 0;
        if (!typed) Section(title);
        foreach (var l in found) Add(l);
        if (typed && found.Count == 0)
        {
            var none = Theme.T(Tr("맞는 언어 없음", "No matching language"), 12, Theme.P.TextFaint, Theme.Regular, false);
            none.Margin = new Thickness(16, 6, 16, 6);
            list.Children.Add(none);
        }
        if (typed && !found.Any(l => l.Tag == current) && Matches("").FirstOrDefault(l => l.Tag == current) is { } now)
        {
            Section(title);
            Add(now);
        }
        sel = typed ? rows.Count > 0 ? 0 : -1 : rows.FindIndex(x => x.lang.Tag == current);
        Paint();
    }

    private void Section(string text)
    {
        var head = Theme.T(text, 11, Theme.P.TextFaint, Theme.Semi, false);
        head.Margin = new Thickness(16, list.Children.Count == 0 ? 2 : 8, 16, 4);
        list.Children.Add(head);
    }

    private void Add(OcrLanguage l)
    {
        var r = new Row(null, 32) { Margin = new Thickness(MenuCard.Inset, 0, MenuCard.Inset, 0) };
        var check = Theme.Glyph(G.Check, 11, Theme.P.Text);
        check.Width = 14;
        check.VerticalAlignment = VerticalAlignment.Center;
        check.Margin = new Thickness(0, 0, 8, 0);
        check.Visibility = l.Tag == current ? Visibility.Visible : Visibility.Hidden;
        r.Add(check, GridLength.Auto);
        var name = Theme.T(l.Name, 12.5, Theme.P.Text, Theme.Medium);
        name.VerticalAlignment = VerticalAlignment.Center;
        r.Add(name, new GridLength(1, GridUnitType.Star));
        // the English name beside one in another language (it is searched too); 자동's note
        string? tail = l.Tag == OcrLanguages.Auto ? autoNote : l.English != l.Name ? l.English : null;
        if (tail is { Length: > 0 })
        {
            var t = Theme.T(tail, 11, Theme.P.TextFaint, Theme.Regular, false);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 0, 0);
            r.Add(t, GridLength.Auto);
        }
        string tag = l.Tag;
        r.Clicked = () => Pick(tag);
        int at = rows.Count;
        r.MouseEnter += (_, _) => Point(at);
        rows.Add((r, l));
        list.Children.Add(r);
    }

    private void Pick(string tag)
    {
        Close();
        picked?.Invoke(tag);
    }

    private void Paint()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].row.Selected = i == sel;
        if (sel >= 0 && sel < rows.Count) rows[sel].row.BringIntoView();
    }

    /// 이슬: the row under the pointer is the chosen one (as ↑↓ choose); the default style lights it alone.
    private void Point(int i)
    {
        if (!UiStyle.Dew || i == sel || !pointer.Moved) return;
        sel = i;
        for (int k = 0; k < rows.Count; k++) rows[k].row.Selected = k == sel;
    }

    /// The keys typed in the search line that move, pick or close; true when one of them was.
    private bool HandleKey(Key key)
    {
        switch (key)
        {
            case Key.Down:
            case Key.Up:
                sel = MenuSelection.Step(sel, rows.Count, key == Key.Down);
                Paint();
                return true;
            case Key.Enter:
                if (sel >= 0 && sel < rows.Count) Pick(rows[sel].lang.Tag);
                return true;
            case Key.Escape:
                Close();
                return true;
        }
        return false;
    }

    /// QA: the card as it is with `query` typed, taken out of its popup (never opened on a screen) to be drawn where the
    /// caller puts it. The menu is used up by it.
    public SmoothBorder Sample(string title, string current, string? autoNote, string query)
    {
        Set(title, current, autoNote, null, query);
        hint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        popup.Child = null;
        return card;
    }
}
