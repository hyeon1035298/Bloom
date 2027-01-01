using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 메모: the list of notes (search, pinned first) and one note open to write in (MdPane: written first, 보기 draws it
/// as Markdown); every keystroke and ticked box is kept.
internal sealed class NotesTool : ITool
{
    /// As much of a note's title as a line that names it takes.
    private const int SaidTitle = 20;

    private readonly Grid view = new();
    private readonly Grid listPage = new();
    private readonly Grid page = new();
    private readonly ToolRows<Note> list;
    private readonly TextBox search;
    private readonly StackPanel head = new() { Orientation = Orientation.Horizontal };
    private readonly Border modeSlot = new(); // the open note's 보기 / 편집
    private readonly SmoothBorder addButton;
    public event Action? CaptionChanged;
    public string? Caption => note?.Title;
    private readonly TextBlock saved;
    private readonly ToastCard toast = new() { Margin = ToolUi.ToastRoom };
    private Note? note; // the open one; null: the list
    private MdPane? pane; // the open note's text
    private DateTime? written; // when the list's or the open note's times were written (null: the line says 저장됨)

    public string Key => "notes";
    public string Name => Tr("메모", "Notes");
    public char Glyph => G.Document;
    public FrameworkElement View => view;
    public FrameworkElement? Head => head;
    public string? State => note?.Id;

    public NotesTool(string? noteId)
    {
        // the list: a search field, a new note, the notes
        listPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listPage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var (field, box) = ToolUi.Field(Tr("메모 찾기, Enter로 새 메모", "Search notes, press Enter for new note"));
        search = box;
        field.Margin = new Thickness(12, 10, 12, 4);
        listPage.Children.Add(field);
        list = new ToolRows<Note>(new Thickness(6, 4, 6, 8), NoteRow);
        Grid.SetRow(list, 1);
        listPage.Children.Add(list);
        search.TextChanged += (_, _) => Fill();
        // shown again (a docked tool hides with the launcher): the list's or the open note's "5분 전" counted from now
        ToolUi.AgoWhenShown(view, () => written, () =>
        {
            if (note is { } n) ShowKept(n);
            else Fill();
        });
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            e.Handled = true;
            string q = search.Text.Trim();
            var hit = q.Length == 0 ? null : Notes.Matching(q).FirstOrDefault();
            Open(hit ?? Notes.New(q));
        };

        // one note: the text (a pane per note, Open), and when it was kept
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        saved = Theme.T("", 12, Theme.P.TextFaint);
        saved.Margin = new Thickness(15, 7, 15, 8);
        var foot = new StackPanel { Children = { RuledRows.Line(default), saved } }; // it stays while the note scrolls
        Grid.SetRow(foot, 1);
        page.Children.Add(foot);
        page.Visibility = Visibility.Collapsed;
        view.Children.Add(listPage);
        view.Children.Add(page);
        view.Children.Add(toast);

        addButton = ToolUi.Button(G.Add, Tr("새 메모", "New note"), New);
        head.Children.Add(modeSlot);
        head.Children.Add(addButton);

        Notes.Changed += OnChanged;
        Open(noteId is null ? null : Notes.Find(noteId));
    }

    public void Back() => Open(null);

    public void New() => Open(Notes.New());

    public void FoldViewSwitch(bool narrow) =>
        modeSlot.Visibility = pane is null || narrow ? Visibility.Collapsed : Visibility.Visible;

    public ActionItem? FoldedSwitch => pane is { } p && modeSlot.Visibility == Visibility.Collapsed
        ? new() { Glyph = p.InView ? G.Pen : G.View, Title = (string)p.ToggleButton.ToolTip, Run = () => p.InView = !p.InView }
        : null;

    public void DeleteOpen()
    {
        if (note is { } n) Delete(n, toast.SayUndo); // OnChanged leaves the editor only if the deletion succeeded
    }

    /// Shows a note by its id (the search line's results open their note here); the one already open stays as it is
    /// (보기 or 편집; what was written into it is in its pane already, OnChanged).
    public void Show(string id)
    {
        if (Notes.Find(id) is { } n && !ReferenceEquals(n, note)) Open(n);
    }

    /// QA: a note being written, as typed so far (a new one on the first call).
    public void TypeForQa(string text)
    {
        if (note is null) Open(Notes.New());
        if (pane is null) return;
        pane.Text = text;
        Typed(text);
    }

    /// QA: the open note's pane (보기, the text size).
    public MdPane? PaneForQa => pane;

    private void Open(Note? n)
    {
        var was = note;
        note = n;
        // An empty note left behind just goes. Its change notification belongs to the new selection.
        if (was is not null && !ReferenceEquals(was, n) && was.Text.Trim().Length == 0 && Notes.Find(was.Id) is not null) Notes.Delete(was);
        listPage.Visibility = n is null ? Visibility.Visible : Visibility.Collapsed;
        page.Visibility = n is null ? Visibility.Collapsed : Visibility.Visible;
        modeSlot.Visibility = n is null ? Visibility.Collapsed : Visibility.Visible;
        addButton.Visibility = n is null ? Visibility.Visible : Visibility.Collapsed;
        if (pane is not null) page.Children.Remove(pane);
        pane = null;
        modeSlot.Child = null;
        if (n is null)
        {
            search.Clear();
            Fill();
        }
        else
        {
            var p = new MdPane(n.Text, false, null, false, false);
            p.OpenLink = url => DocWindow.FollowLink(url, null, p); // a note has no folder: absolute links only
            pane = p;
            pane.Edited += () => Typed(p.Text);
            page.Children.Insert(0, pane);
            modeSlot.Child = pane.ToggleButton;
            ShowKept(n);
        }
        CaptionChanged?.Invoke();
        FocusFirst();
    }

    /// The open note's line: when it was last kept.
    private void ShowKept(Note n)
    {
        saved.Text = Tr($"자동 저장, {ToolUi.Ago(n.UpdatedAt)}", $"Auto-saved, {ToolUi.Ago(n.UpdatedAt)}");
        written = DateTime.Now;
    }

    /// The open note's text as typed (or a box ticked in 보기): kept.
    private void Typed(string text)
    {
        if (note is null) return;
        Notes.SetText(note, text);
        saved.Text = Tr("저장됨", "Saved");
        written = null; // no time in the line
    }

    /// The note goes to the Recycle Bin (Notes.Delete), and `undo` is told so with the way back; an empty one leaves nothing
    /// to bring back. One the Recycle Bin did not take stays, and a card says so.
    internal static bool Delete(Note n, Action<string, Action>? undo = null)
    {
        if (Notes.Delete(n))
        {
            string title = n.Title.Length > SaidTitle ? n.Title[..SaidTitle] + "…" : n.Title;
            if (n.Text.Trim().Length > 0) undo?.Invoke(Tr($"‘{title}’ 휴지통으로 보냄", $"Moved ‘{title}’ to Recycle Bin"), () => Notes.Restore(n));
            return true;
        }
        Notices.Result(false, Tr("메모", "Notes"), Tr("메모를 휴지통으로 보내지 못함", "Could not move note to Recycle Bin"), Tr("다시 시도하세요", "Please try again"));
        return false;
    }

    private void OnChanged(Note? changed)
    {
        // A reload can replace the open note. After a deletion there is no longer a note to save edits to.
        if (changed is null && note is { } was)
        {
            if (Notes.Find(was.Id) is not { } now)
            {
                Open(null);
                return;
            }
            if (!ReferenceEquals(now, was)) changed = note = now;
        }
        // the list follows every change; the open note what was written into it elsewhere (the AI's WriteNote) — its own
        // keystrokes and ticks are in the pane already
        if (note is null) Fill();
        else if (ReferenceEquals(changed, note) && pane is { } p)
        {
            if (p.Text != note.Text) p.Text = note.Text;
            CaptionChanged?.Invoke();
        }
    }

    private void Fill()
    {
        written = DateTime.Now;
        list.ItemsSource = null;
        list.Items.Clear();
        string q = search.Text.Trim();
        var notes = Notes.Matching(q).ToList();
        if (notes.Count == 0)
        {
            list.Items.Add(q.Length == 0
                ? EmptyState.Small(Tr("저장된 메모 없음", "No notes yet"), Tr("위에 입력하고 Enter로 저장하세요", "Type above and press Enter to save"))
                : EmptyState.Small(Tr("검색된 메모 없음", "No matching notes"), Tr("Enter를 눌러 새 메모로 저장하세요", "Press Enter to save as a new note")));
            return;
        }
        list.ItemsSource = notes;
    }

    /// The note's title over how it goes on, when it was written at the end. A pinned one has a star in place of the
    /// page. Its steps come in the time's place under the pointer and with the keyboard, in room that is always kept.
    private FrameworkElement NoteRow(Note n)
    {
        var pin = ToolUi.Button(n.Pinned ? G.StarFill : G.Star, n.Pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top"), () => Notes.SetPinned(n, !n.Pinned), n.Pinned ? Theme.P.Text : null);
        var delete = ToolUi.Button(G.Delete, Tr("휴지통으로 보내기", "Move to Recycle Bin"), () => Delete(n, toast.SayUndo));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { pin, delete } };
        var when = ToolLine.End(ToolUi.Ago(n.UpdatedAt));
        when.HorizontalAlignment = HorizontalAlignment.Right;
        string rest = string.Join(" ", n.Body.Select(line => line.Trim()));
        var row = ToolUi.Row(ToolLine.Make(ToolLine.Glyph(n.Pinned ? G.StarFill : G.Document), ToolLine.Words(ToolLine.Name(n.Title), rest), new Grid { Children = { when, buttons } }), () => Open(n), n.Title);
        if (n.Pinned) System.Windows.Automation.AutomationProperties.SetItemStatus(row, Tr("고정됨", "Pinned"));
        void Steps()
        {
            bool here = row.IsMouseOver || row.IsKeyboardFocusWithin;
            // by its opacity and not hidden, so that Tab gets from the row to its steps
            buttons.Opacity = here ? 1 : 0;
            buttons.IsHitTestVisible = here;
            when.Visibility = here ? Visibility.Hidden : Visibility.Visible;
        }
        Steps();
        row.MouseEnter += (_, _) => Steps();
        row.MouseLeave += (_, _) => Steps();
        row.IsKeyboardFocusWithinChanged += (_, _) => Steps();
        return row;
    }

    public void FocusFirst()
    {
        UIElement target = pane?.KeyTarget ?? search;
        target.Dispatcher.BeginInvoke(() =>
        {
            if (Window.GetWindow(target) is { IsActive: false }) return; // shown for the AI beside a chat: the keyboard stays in the chat
            target.Focus();
            Keyboard.Focus(target);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    public void Closed()
    {
        Notes.Changed -= OnChanged;
        if (note is { } n && n.Text.Trim().Length == 0 && Notes.Find(n.Id) is not null) Notes.Delete(n);
    }
}
