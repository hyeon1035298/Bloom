using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The list the translation window's two language chips open (읽을 언어, 번역할 언어): a search line with the keyboard in
/// it, then 자동 and the languages the OCR reads, the current one ✓. Typing keeps the languages whose name, English name
/// or tag match, with the current one still under the list's title; ↑↓ move, Enter picks, Esc or a click outside closes.
/// Drawn like the other menus (PickerMenu), and left out of screen captures like the window it belongs to.
internal sealed class LanguageMenu
{
    private const double Width = 264;

    private readonly LightPopup popup;
    private readonly SmoothBorder card;
    private readonly TextBox search;
    private readonly StackPanel list = new();
    private readonly ScrollViewer scroller;
    private readonly List<(Row row, OcrLanguage lang)> rows = new();
    private string title = "", current = OcrLanguages.Auto;
    private string? autoNote;
    private Action<string>? picked;
    private int sel = -1;

    public bool IsOpen => popup.IsOpen;

    public event Action? Closed;

    public LanguageMenu()
    {
        var field = MenuLine.Search(Tr("언어 검색", "Search languages"), out search);
        search.TextChanged += (_, _) => Fill();
        search.PreviewKeyDown += (_, e) => e.Handled = HandleKey(e.Key);
        scroller = PickerSpace.Scroller(list);
        scroller.MaxHeight = PickerSpace.MenuLimit;
        var stack = new StackPanel { Children = { field, scroller } };
        card = MenuCard.Make(stack, new Thickness(0, 0, 0, MenuCard.Inset), width: Width);
        popup = new LightPopup { Child = card };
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
        MenuCard.Fit(card, scroller, PickerSpace.MenuLimit, anchor);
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
            Section(Tr("맞는 언어 없음", "No matching language"));
        }
        if (typed && !found.Any(l => l.Tag == current) && Matches("").FirstOrDefault(l => l.Tag == current) is { } now)
        {
            Section(title);
            Add(now);
        }
        sel = typed ? rows.Count > 0 ? 0 : -1 : rows.FindIndex(x => x.lang.Tag == current);
        Paint();
    }

    private void Section(string text) => list.Children.Add(MenuLine.Section(text));

    private void Add(OcrLanguage l)
    {
        // the English name beside one in another language (it is searched too); 자동's note
        string? tail = l.Tag == OcrLanguages.Auto ? autoNote : l.English != l.Name ? l.English : null;
        var r = MenuLine.Make(list, l.Name, check: l.Tag == current, note: tail);
        string tag = l.Tag;
        r.Clicked = () => Pick(tag);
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
        popup.Child = null;
        return card;
    }
}
