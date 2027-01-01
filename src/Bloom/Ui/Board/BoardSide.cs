using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Board.App;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The window's left side: 보드 목록 or 목차 under a head that switches between them and folds the side away, and the
/// line that offers a deleted board back. It stays while the window goes from one board to another. The document view
/// shows its outline; the board list comes back with the board when that was up before.
internal sealed class BoardSide : Grid, IStyled
{
    private const string BoardsKey = "boards", OutlineKey = "outline";

    /// From the side's left edge to its head's words, which stand over the rows' pictures.
    private const double HeadLead = 16;

    private readonly DockPanel head = new() { LastChildFill = false };
    private readonly BoardWordSwitch words;
    private readonly SmoothBorder fold;
    private readonly BoardList list;
    private readonly BoardOutline outline;
    private readonly BoardToast undoBar = new();
    private readonly Grid body = new() { ClipToBounds = true };
    private readonly Border plate = new();

    /// How long a deleted board is offered back.
    private static readonly TimeSpan BackStay = TimeSpan.FromSeconds(20);

    private BoardPage? page;
    private bool inDocument, listBefore, over;

    public BoardSide(BoardManager manager, IBoardShelf shelf)
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardHeaderBar.BarHeight) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        words = new BoardWordSwitch([(BoardsKey, Tr("보드 목록", "Boards")), (OutlineKey, Tr("목차", "Outline"))], BoardsKey);
        words.Picked += _ =>
        {
            listBefore = false; // the user's own choice now
            Sync();
        };
        fold = BoardPanelKit.IconButton(G.Left, Tr("접기", "Fold"), shelf.FoldSide);
        WindowChrome.SetIsHitTestVisibleInChrome(fold, true);
        DockPanel.SetDock(fold, Dock.Right);
        head.Children.Add(fold);
        head.Children.Add(words);
        Children.Add(head);
        Children.Add(new PartLine { VerticalAlignment = VerticalAlignment.Bottom });

        list = new BoardList(manager, shelf);
        outline = new BoardOutline { Visibility = Visibility.Collapsed };
        undoBar.HorizontalAlignment = HorizontalAlignment.Stretch;
        undoBar.Margin = new Thickness(BoardList.SidePad, 0, BoardList.SidePad, BoardList.SidePad);
        undoBar.IsVisibleChanged += (_, _) => KeepFoot();
        undoBar.SizeChanged += (_, _) => KeepFoot();
        body.Children.Add(list);
        body.Children.Add(outline);
        body.Children.Add(undoBar);
        plate.Child = new ContentCard(new Thickness(GlassFrame.CardEdge, 0, 0, GlassFrame.CardEdge)) { Child = body };
        SetRow(plate, 1);
        Children.Add(plate);

        var edge = new PartLine(upright: true) { HorizontalAlignment = HorizontalAlignment.Right };
        SetRowSpan(edge, 2);
        Children.Add(edge);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Sync();
        };
        Restyle();
    }

    public BoardSideTab Tab => words.Value == OutlineKey ? BoardSideTab.Outline : BoardSideTab.Boards;

    /// The board list (tests, QA).
    internal BoardList List => list;

    internal BoardToast UndoBar => undoBar;

    /// The board the outline lists and the list marks, from now on.
    public void Follow(BoardPage next)
    {
        Unfollow();
        page = next;
        next.State.UiModeChanged += OnUiMode;
        next.State.SnapshotChanged += OnSnapshot;
        outline.Follow(next.State, next.Pictures, next.NewMarkdownCard);
        OnUiMode();
        Sync();
    }

    private void Unfollow()
    {
        if (page is not { } last) return;
        last.State.UiModeChanged -= OnUiMode;
        last.State.SnapshotChanged -= OnSnapshot;
        page = null;
    }

    public void ShowTab(BoardSideTab tab)
    {
        words.Set(tab == BoardSideTab.Outline ? OutlineKey : BoardsKey);
        Sync();
    }

    /// The boards read again, when the list is what shows.
    public void Refresh()
    {
        if (Tab == BoardSideTab.Boards && IsVisible) list.Refresh();
    }

    /// The list with the board's name ready to be typed over.
    public void BeginRename(string boardId)
    {
        ShowTab(BoardSideTab.Boards);
        list.BeginRename(boardId);
    }

    /// `name` was just deleted: the line that brings it back, for a while. A second one takes the first one's place; the
    /// boards stay in the trash folder either way.
    public void OfferBack(string name, ImageSource? picture, Action undo) => undoBar.Show(
        Tr($"{name} 삭제", $"Deleted {name}"),
        undo,
        picture is null ? BoardListRow.Ground() : new ImageBrush(picture) { Stretch = Stretch.UniformToFill },
        BackStay);

    /// The list's last rows can be scrolled clear of that line.
    private void KeepFoot() => list.SetFoot(undoBar.Visibility == Visibility.Visible ? undoBar.ActualHeight + undoBar.Margin.Bottom : 0);

    /// It lies over the board instead of beside it: a ground of its own.
    public void SetOver(bool on)
    {
        if (over == on) return;
        over = on;
        Restyle();
    }

    public bool HandleKey(Key key) => list.HandleKey(key);

    public void Restyle()
    {
        double air = BoardWindowLayout.Air;
        Background = over ? Theme.P.Solid : Brushes.Transparent;
        head.Margin = new Thickness(HeadLead + air, 0, BoardList.RowsPad + air, 0);
        plate.Padding = new Thickness(0, 0, over ? air : 0, 0); // beside the board, the board's plate keeps that room
        fold.Restyle();
        words.Restyle();
        undoBar.Restyle();
        list.Restyle();
        outline.Sync();
        Refresh();
    }

    /// The board it followed may go on without it.
    public void Close()
    {
        undoBar.Close();
        Unfollow();
        outline.Follow(null, null, null);
    }

    private void OnUiMode()
    {
        if (page is null) return;
        bool document = page.State.ViewMode == BoardViewMode.Document;
        if (inDocument == document) return;
        inDocument = document;
        if (document)
        {
            listBefore = Tab == BoardSideTab.Boards;
            ShowTab(BoardSideTab.Outline);
        }
        else if (listBefore)
        {
            listBefore = false;
            ShowTab(BoardSideTab.Boards);
        }
    }

    private void OnSnapshot()
    {
        if (page is not null && Tab == BoardSideTab.Boards && IsVisible) list.Touch(page.State.Doc);
    }

    private void Sync()
    {
        bool boards = Tab == BoardSideTab.Boards;
        list.Visibility = boards ? Visibility.Visible : Visibility.Collapsed;
        outline.Visibility = boards ? Visibility.Collapsed : Visibility.Visible;
        if (boards) Refresh();
    }
}
