using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// 보드 목록 in the window's left side: 새 보드, a box that finds a board by its name, and every board as a row, the one
/// changed last on top. A press on a row shows that board in the window; its 더보기 names, exports and deletes it.
internal sealed class BoardList : Grid
{
    /// From the side's edges to what is in it, and to the rows, whose planes reach further out than their words.
    public const double SidePad = 12, RowsPad = 8;

    /// Under this width the rows are the short ones.
    private const double NarrowUnder = 290;

    private readonly BoardManager manager;
    private readonly IBoardShelf shelf;
    private readonly TextBox find;
    private readonly ChoiceList rows = new();
    private readonly ScrollViewer scroll;
    private readonly FrameworkElement none;
    private readonly PopupMenu menu = new();
    private readonly Dictionary<string, BoardListRow> known = new(StringComparer.Ordinal);
    private List<BoardIndexEntry> boards = [];
    private List<BoardListRow> listed = [];
    private BoardListRow? menuRow;
    private bool narrow;

    public BoardList(BoardManager manager, IBoardShelf shelf)
    {
        this.manager = manager;
        this.shelf = shelf;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var add = BoardPanelKit.AddStep(Tr("새 보드", "New board"), shelf.NewBoard);
        add.Margin = new Thickness(SidePad, SidePad, SidePad, 0);
        Children.Add(add);

        find = BoardPanelKit.TextInput("", multiline: false);
        AutomationProperties.SetName(find, Tr("보드 찾기", "Find a board"));
        find.TextChanged += (_, _) => Show();
        find.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || find.Text.Length == 0) return;
            find.Clear();
            e.Handled = true;
        };
        var field = FindField();
        SetRow(field, 1);
        Children.Add(field);

        none = EmptyState.Small(Tr("검색된 보드 없음", "No board has that name"));
        none.Visibility = Visibility.Collapsed;
        BoardSideRow.TakeArrows(rows);
        var body = new StackPanel();
        body.Children.Add(rows);
        body.Children.Add(none);
        scroll = ToolUi.Scroll(body);
        scroll.ScrollChanged += (_, _) => ShowPictures();
        SetRow(scroll, 2);
        Children.Add(scroll);
        menu.Closed += OnMenuClosed;
        SizeChanged += OnSized;
        SetFoot(0);
    }

    /// The rows 보드 찾기 keeps off the list are not in the window's tree: they take another style here.
    public void Restyle()
    {
        foreach (var row in known.Values) row.Restyle();
    }

    /// The boards read again and the rows brought in line with them.
    public void Refresh()
    {
        boards = manager.ListLive();
        Show();
    }

    /// The rows of the boards last read that 보드 찾기 lets through; rows that stay are kept.
    private void Show()
    {
        string words = find.Text.Trim();
        var next = new List<BoardListRow>();
        foreach (var board in boards)
        {
            if (words.Length > 0 && !BoardListRow.NameOf(board).Contains(words, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (!known.TryGetValue(board.Id, out var row))
            {
                known[board.Id] = row = new BoardListRow(board, r => shelf.ShowBoard(r.Entry.Id), OpenMenu, (r, name) => shelf.RenameBoard(r.Entry.Id, name));
                row.SetNarrow(narrow);
            }
            row.Update(board, board.Id == shelf.ShownId);
            next.Add(row);
        }
        foreach (string gone in known.Keys.Except(boards.Select(b => b.Id)).ToList()) known.Remove(gone);
        none.Visibility = next.Count == 0 && words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!next.SequenceEqual(listed))
        {
            int at = listed.FindIndex(r => r.Face.IsKeyboardFocused);
            var focused = at < 0 ? null : listed[at];
            listed = next;
            rows.Children.Clear();
            foreach (var row in listed) rows.Children.Add(row.Face);
            if (focused is not null)
            {
                if (listed.Count == 0) find.Focus();
                else (listed.Contains(focused) ? focused : listed[Math.Min(at, listed.Count - 1)]).Face.Focus();
            }
        }
        rows.Choose(listed.Find(r => r.Entry.Id == shelf.ShownId)?.Face, shelf.ShownId);
        ShowPictures();
    }

    /// The shown board changed: its own row says so, the order of the rows waits for the next Refresh.
    public void Touch(BoardDoc doc)
    {
        int at = boards.FindIndex(b => b.Id == doc.Meta.Id);
        if (at < 0) return;
        int cards = doc.Items.Count(i => i.DeletedAt is null);
        if (boards[at].Title == doc.Meta.Title && boards[at].ItemCount == cards) return;
        boards[at] = new BoardIndexEntry { Id = doc.Meta.Id, Title = doc.Meta.Title, UpdatedAt = doc.Meta.UpdatedAt, ItemCount = cards, LinkedPath = boards[at].LinkedPath };
        if (known.TryGetValue(doc.Meta.Id, out var row)) row.Update(boards[at], true);
    }

    /// The row's name opened for typing (a board just made).
    public void BeginRename(string boardId)
    {
        if (find.Text.Length > 0) find.Clear();
        EndRename();
        if (!known.TryGetValue(boardId, out var row)) return;
        row.Face.BringIntoView();
        row.BeginRename();
    }

    /// A press on `at` (null: the board shown changed) keeps the name being typed; most of the window takes no focus, so
    /// the box would not hear of it by itself.
    public void EndRename(Visual? at = null)
    {
        foreach (var row in known.Values.ToList()) row.EndRename(at);
    }

    /// The picture a row shows, for the line that offers a deleted board back.
    public ImageSource? PictureOf(string boardId) => known.TryGetValue(boardId, out var row) ? row.Picture : null;

    /// The open menu's keys.
    public bool HandleKey(Key key) => menu.IsOpen && menu.HandleKey(key);

    /// Room at the list's end, `height` more while the line that offers a deleted board back is over it.
    public void SetFoot(double height) => rows.Margin = new Thickness(RowsPad, 0, RowsPad, RowsPad + height);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ShowPictures();
    }

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged && narrow != ActualWidth < NarrowUnder)
        {
            narrow = !narrow;
            foreach (var row in known.Values) row.SetNarrow(narrow);
        }
        ShowPictures();
    }

    /// The rows in sight, and one either way, get their pictures.
    private void ShowPictures()
    {
        if (!IsVisible || listed.Count == 0) return;
        double tall = narrow ? BoardListRow.Short : BoardListRow.Tall;
        int first = Math.Max(0, (int)(scroll.VerticalOffset / tall) - 1);
        int last = Math.Min(listed.Count - 1, (int)((scroll.VerticalOffset + Math.Max(scroll.ActualHeight, tall)) / tall) + 1);
        int pixels = (int)Math.Ceiling(BoardListRow.ThumbWidth * VisualTreeHelper.GetDpi(this).DpiScaleX);
        var colors = BoardCanvasColors.FromTheme();
        void Load(BoardIndexEntry board, Action<ImageSource> shown) => BoardCovers.Load(manager, board.Id, board.UpdatedAt, pixels, colors, shown);
        for (int i = first; i <= last; i++) listed[i].ShowPicture(pixels, colors, Load);
    }

    private void OpenMenu(BoardListRow row, FrameworkElement? under)
    {
        string id = row.Entry.Id;
        menu.Close(); // a second row's menu: the first row's button goes
        menuRow = row;
        row.SetMenuOpen(true);
        menu.Open(MenuItems(id), under);
    }

    /// What the menu of the board `id` offers (the row's menu, QA).
    internal List<ActionItem> MenuItems(string id)
    {
        List<ActionItem> items =
        [
            new() { Glyph = G.Pen, Title = Tr("이름 바꾸기", "Rename"), Run = () => BeginRename(id) },
            new() { Glyph = G.Save, Title = Tr("파일로 내보내기", "Export to a file"), Run = () => shelf.ExportBoard(id) },
            new() { Glyph = G.Folder, Title = Tr("폴더 열기", "Open folder"), Run = () => shelf.OpenFolder(id) },
            new() { Title = "" },
            new() { Glyph = G.Delete, Title = Tr("삭제", "Delete"), Danger = true, Run = () => shelf.DeleteBoard(id) },
        ];
        // a board is open in one window at most: the one shown here has its window already
        if (id != shelf.ShownId) items.Insert(1, new() { Glyph = G.NewWindow, Title = Tr("새 창에서 열기", "Open in a new window"), Run = () => shelf.OpenInNewWindow(id) });
        return items;
    }

    private void OnMenuClosed()
    {
        menuRow?.SetMenuOpen(false);
        menuRow = null;
    }

    private SmoothBorder FindField()
    {
        var hint = Theme.T(Tr("보드 찾기", "Find a board"), find.FontSize, Theme.P.TextFaint);
        hint.IsHitTestVisible = false;
        find.TextChanged += (_, _) => hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var glass = Theme.Glyph(G.Search, 13, Theme.P.TextFaint);
        glass.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(glass, Dock.Left);
        var both = new Grid();
        both.Children.Add(hint);
        both.Children.Add(find);
        var line = new DockPanel();
        line.Children.Add(glass);
        line.Children.Add(both);
        var well = BoardPanelKit.Well(find, content: line);
        well.Margin = new Thickness(SidePad, 8, SidePad, 8);
        return well;
    }
}
