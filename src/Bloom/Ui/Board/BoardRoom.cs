using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// One open board with the left side (the board list and the outline) and the board's chat column: the whole of a board
/// window, and the launcher's board view. A board picked from the list takes the last one's place. Here is how the width
/// is shared out and what of the side is seen: beside the board, folded to its tab, or for a while over the board where
/// both it and the column have no room. What the list can do is in BoardRoom.Shelf.cs.
internal sealed partial class BoardRoom : Grid, IStyled
{
    private readonly BoardManager manager;
    private readonly IBoardPlace place;
    private readonly Func<string> viewerHtmlProvider;
    private readonly ColumnDefinition sideColumn = new() { Width = new GridLength(0) };
    private readonly BoardSide side;
    private readonly BoardFoldTab foldTab;
    private BoardPage page;

    /// Whether a fold is kept for the board windows opened later (Settings.BoardSideFolded).
    private readonly bool keepsFold;
    private bool folded;

    /// The side stepped aside for the chat column was called back: it lies over the board until it is left.
    private bool peeking;

    private BoardWindowLayout shares;

    /// What the place's own buttons take of the head, at its start and at its end.
    private double headLead, headTail;

    private bool closed;

    /// `page`: the first board. `keepsFold`: the side starts as the user left it in a board window and a fold is kept;
    /// else it starts folded and nothing is.
    public BoardRoom(BoardManager manager, IBoardPlace place, BoardPage page, Func<string> viewerHtmlProvider, bool keepsFold)
    {
        this.manager = manager;
        this.place = place;
        this.page = page;
        this.viewerHtmlProvider = viewerHtmlProvider;
        this.keepsFold = keepsFold;
        folded = !keepsFold || Settings.Current.BoardSideFolded;
        side = new BoardSide(manager, this);
        foldTab = new BoardFoldTab(UnfoldSide);

        ColumnDefinitions.Add(sideColumn);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SetColumn(foldTab, 1);
        SetZIndex(foldTab, 1);
        Children.Add(foldTab);
        SetZIndex(side, 2);
        Children.Add(side);
        PlacePage(page);
        side.Follow(page);
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Share();
        };
    }

    public BoardPage Page => page;

    internal BoardSide Side => side;

    internal BoardWindowLayout Shares => shares;

    /// The board's name changed, or another board is shown.
    public event Action? TitleChanged;

    /// The place's own buttons stand over the head's ends. With some at its start the side keeps clear of them too, under
    /// the head.
    public void SetHead(double lead, double tail)
    {
        (headLead, headTail) = (lead, tail);
        side.Margin = new Thickness(0, lead > 0 ? BoardHeaderBar.BarHeight : 0, 0, 0);
        ShowSide();
    }

    public void Restyle()
    {
        if (closed) return;
        side.Restyle();
        foldTab.Restyle();
        page.Restyle();
        Share();
    }

    /// The boards read again.
    public void Refresh() => side.Refresh();

    /// A key anywhere in the room, before whatever has the focus gets it.
    public void OnKey(KeyEventArgs e)
    {
        if (side.HandleKey(e.Key) || (e.Key == Key.Escape && ClosePeek()))
        {
            e.Handled = true;
            return;
        }
        // the list's own boxes (a name, 보드 찾기) take every key typed in them, and F2 there names the row it is on
        if (side.IsKeyboardFocusWithin && (Keyboard.FocusedElement is TextBox || e.Key == Key.F2)) return;
        page.OnKey(e);
    }

    /// A press beside the side that lies over the board puts it away, and one beside a board's name being typed keeps the
    /// name; the press goes on to what it was made on.
    public void OnPress(MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Visual at) return;
        side.List.EndRename(at);
        if (peeking && !at.IsDescendantOf(side)) ClosePeek();
    }

    /// Writes what is being typed anywhere in the room; false when the board could not be written (BoardPage).
    public bool CommitPendingEdits()
    {
        side.List.EndRename();
        return page.CommitPendingEdits();
    }

    /// The room is done with. Its page goes too, what was being typed written first, or is `kept` for another room.
    public void Close(bool kept = false)
    {
        if (closed) return;
        LeavePage(page, kept);
        closed = true;
        side.Close();
    }

    private void PlacePage(BoardPage next)
    {
        next.Shelf = this;
        SetColumn(next, 1);
        Children.Insert(0, next);
        next.RoomChanged += Share;
        next.TitleChanged += OnTitleChanged;
    }

    private void LeavePage(BoardPage last, bool kept)
    {
        last.RoomChanged -= Share;
        last.TitleChanged -= OnTitleChanged;
        if (kept) last.CloseCards();
        else last.Dispose();
        last.Shelf = null;
        Children.Remove(last);
    }

    private void OnTitleChanged() => TitleChanged?.Invoke();

    private void Share()
    {
        if (!closed && ActualWidth > 0) Share(ActualWidth);
    }

    /// The widths for a room `total` wide, as they are wanted now.
    public void Share(double total)
    {
        double before = shares.Side;
        shares = BoardWindowLayout.For(total, !folded, page.ChatWanted);
        if (!shares.SideAside) peeking = false;

        if (shares.Side != before) page.LeftEdgeMoves(shares.Side - before);
        sideColumn.Width = new GridLength(shares.Side);
        page.SetChatWidth(shares.Chat);
        ShowSide();
    }

    private void ShowSide()
    {
        bool beside = shares.Side > 0;
        SetColumn(side, beside ? 0 : 1);
        side.Width = beside ? double.NaN : BoardWindowLayout.SideWide;
        side.HorizontalAlignment = beside ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        side.SetOver(!beside);
        side.Visibility = beside || peeking ? Visibility.Visible : Visibility.Collapsed;
        foldTab.Visibility = SideShown ? Visibility.Collapsed : Visibility.Visible;
        page.Surface.LeftReserve = beside ? 0 : BoardFoldTab.TabWidth;
        page.SetHeadRoom(Math.Max(0, headLead - shares.Side), headTail);
    }

    private bool SideShown => side.Visibility == Visibility.Visible;

    /// The side's own chevron.
    public void FoldSide()
    {
        if (!ClosePeek()) SetFolded(true);
    }

    public void UnfoldSide()
    {
        if (!shares.SideAside)
        {
            SetFolded(false);
            return;
        }
        peeking = true;
        ShowSide();
    }

    /// The side out, or away again.
    public void ToggleSide()
    {
        if (SideShown) FoldSide();
        else UnfoldSide();
    }

    private void SetFolded(bool on)
    {
        folded = on;
        if (keepsFold)
        {
            Settings.Current.BoardSideFolded = on;
            Settings.Save();
        }
        Share();
    }

    /// False when the side does not lie over the board.
    private bool ClosePeek()
    {
        if (!peeking) return false;
        peeking = false;
        ShowSide();
        return true;
    }
}
