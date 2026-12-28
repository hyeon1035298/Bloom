using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The conversation a ReadText sits in (ChatView): where the keyboard goes back to and where "복사했어요" shows.
internal interface IComposerHost
{
    void FocusComposer();

    void ShowToast(string text);
}

/// Text in a conversation that can be dragged over and copied (Ctrl+C or the right button), across paragraphs, lists
/// and tables: a read-only RichTextBox with no frame, caret or scrolling of its own. Copying gives plain text without
/// the joiners Hangul.KeepAll puts between Korean letters. The wheel scrolls the conversation, not this; any key but a
/// copy or a selection key hands the keyboard back to the composer (the search line or the chat window's input), and
/// so does a click that selects nothing.
internal sealed class ReadText : RichTextBox
{
    /// What Plain(fit) leaves after its widest line, for the selection's end and rounding.
    public const double FitRoom = 6;

    private double? natural; // Plain(fit): the widest line's width, so a short message makes a narrow bubble
    private PopupMenu? menu;

    public ReadText(FlowDocument doc)
    {
        Document = doc;
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsDocumentEnabled = true; // links and the code blocks' 복사 take clicks
        IsUndoEnabled = false;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        Background = Brushes.Transparent;
        Foreground = Theme.P.Text;
        SelectionBrush = Theme.P.Selection;
        SelectionOpacity = 1;
        FocusVisualStyle = null;
        Cursor = Cursors.IBeam;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        DataObject.AddCopyingHandler(this, OnCopying);
    }

    /// RichTextBox gives its document 5 px each side with its template: none, so the text lines up with the rest. Taken
    /// away at once, before the text is laid out for the first time, or it is laid out twice.
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Document.PagePadding = new Thickness(0);
    }

    /// One plain paragraph (a question, an error), Korean kept together on wrap; `fit` sizes it to its widest line,
    /// `line` is a line's height in place of the usual.
    public static ReadText Plain(string text, double size, FontWeight weight, Brush? ink = null, bool fit = false, double? line = null)
    {
        var p = Paragraph(size, weight);
        if (line is { } height)
        {
            p.LineHeight = height;
            p.Margin = new Thickness(0);
        }
        if (ink is not null) p.Foreground = ink;
        string shown = Hangul.KeepAll(text.Replace("\r\n", "\n"));
        var lines = shown.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new Run(lines[i]));
        }
        var rt = new ReadText(Doc(size, p));
        if (fit) rt.natural = lines.Max(l => Measure(l, size, weight)) + FitRoom;
        return rt;
    }

    public static FlowDocument Doc(double size, params Block[] blocks)
    {
        var doc = new FlowDocument { FontFamily = Theme.Sans, FontSize = size, Foreground = Theme.P.Text, PagePadding = new Thickness(0), TextAlignment = TextAlignment.Left };
        foreach (var b in blocks) doc.Blocks.Add(b);
        return doc;
    }

    /// A paragraph the way Markdown.Para lays one out (line height 1.6 × the size).
    public static Paragraph Paragraph(double size, FontWeight weight) => new()
    {
        FontSize = size,
        FontWeight = weight,
        LineHeight = Math.Round(size * 1.6),
        Margin = new Thickness(0, 0, 0, 8),
    };

    private static double Measure(string line, double size, FontWeight weight) => TextWidth.Of(line, size, weight);

    protected override Size MeasureOverride(Size constraint)
    {
        if (natural is not { } w)
        {
            if (!double.IsInfinity(constraint.Width)) AnswerTable.Fit(Document.Blocks, constraint.Width);
            return base.MeasureOverride(constraint);
        }
        double width = Math.Min(constraint.Width, w);
        var s = base.MeasureOverride(new Size(width, constraint.Height));
        return new Size(width, s.Height);
    }

    // ── copying ─────────────────────────────────────────────────────────────────────────────────
    /// What a copy puts on the clipboard now: no Korean joiners, no line break at the end, and none of a table's cells
    /// that are only a picture (a bar, read as one space between tabs), so the columns stay the written ones.
    public string SelectedText
    {
        get
        {
            string text = Hangul.Unjoin(Selection.Text);
            if (HasPictureCells(Document.Blocks)) text = text.Replace("\t \t", "\t", StringComparison.Ordinal);
            return text.TrimEnd('\r', '\n');
        }
    }

    private static bool HasPictureCells(BlockCollection blocks) => blocks.Any(block => block switch
    {
        Table table => table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).Any(c => c.Blocks.FirstBlock is BlockUIContainer),
        System.Windows.Documents.Section quote => HasPictureCells(quote.Blocks),
        _ => false,
    });

    /// The box's own copy (and dragging the selection out) would carry rich text with Bloom's colours and the Korean
    /// joiners: it is stopped, and CopyNow puts plain text on the clipboard instead.
    private static void OnCopying(object sender, DataObjectCopyingEventArgs e) => e.CancelCommand();

    private void CopyNow()
    {
        if (CopyOut(this, SelectedText)) Back();
    }

    /// `text` (unless empty) on the clipboard, and "복사 완료" from the conversation or pane `from` sits in.
    public static bool CopyOut(DependencyObject from, string text)
    {
        if (text.Length == 0) return false;
        Launch.Copy(text);
        Above<IComposerHost>(from)?.ShowToast(Tr("복사 완료", "Copied"));
        return true;
    }

    /// The copy keys: Ctrl+C, Ctrl+Insert.
    public static bool IsCopyKey(bool ctrl, Key key) => ctrl && key is Key.C or Key.Insert;

    // ── mouse and keys ──────────────────────────────────────────────────────────────────────────
    /// The conversation around it (null while it isn't shown).
    private IComposerHost? Host() => Above<IComposerHost>(this);

    private static T? Above<T>(DependencyObject from) where T : class
    {
        for (DependencyObject? d = VisualTreeHelper.GetParent(from); d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is T found) return found;
        return null;
    }

    private void Back() => Host()?.FocusComposer();

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        // the inner scroller would keep the wheel even with scrolling off: hand it to the conversation
        e.Handled = true;
        if (VisualTreeHelper.GetParent(this) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = parent });
    }

    // Windows' own Cut / Copy / Paste menu would come up otherwise
    protected override void OnContextMenuOpening(ContextMenuEventArgs e) => e.Handled = true;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Selection.IsEmpty) Back(); // a click that selected nothing: back to typing
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        CopyMenu(ref menu, CopyNow, SelectAllNow);
    }

    /// The right button's menu over text that can be selected (a ReadText, MdView): 복사 and 모두 선택.
    public static void CopyMenu(ref PopupMenu? menu, Action copy, Action selectAll)
    {
        menu ??= new PopupMenu();
        menu.Open(new[]
        {
            new ActionItem { Title = Tr("복사", "Copy"), Keys = "Ctrl+C", Glyph = G.Copy, Run = copy },
            new ActionItem { Title = Tr("모두 선택", "Select all"), Keys = "Ctrl+A", Glyph = G.Page, Run = selectAll },
        });
    }

    private void SelectAllNow()
    {
        Focus();
        SelectAll();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsCopyKey(ctrl, key))
        {
            CopyNow();
            e.Handled = true;
            return;
        }
        bool keeps = (ctrl && key == Key.A)
            || (shift && key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)
            || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt;
        if (!keeps) Back(); // typing goes on in the composer (the key itself follows the focus there)
        base.OnPreviewKeyDown(e);
    }
}
