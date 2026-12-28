using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// How the window lays out its side, the open board and the board's chat column, and what of the side is seen: beside
/// the board, folded to its tab, or for a while over the board in a window too narrow for both it and the column.
internal sealed partial class BoardWindow
{
    /// The window buttons at the top right: each this wide with the gap before it, the last one this far from the edge.
    private const double ButtonWidth = 36, ButtonHeight = 32, ButtonGap = 2, ButtonsRight = 12;

    private readonly ColumnDefinition sideColumn = new() { Width = new GridLength(0) };
    private readonly BoardFoldTab foldTab;

    /// The side was folded by the user, and stays so in the windows opened later (Settings.BoardSideFolded).
    private bool folded = Settings.Current.BoardSideFolded;

    /// The side stepped aside for the chat column was called back: it lies over the board until it is left.
    private bool peeking;

    private BoardWindowLayout shares;

    private static double ButtonsRoom => ((ButtonWidth + ButtonGap) * 3) + ButtonsRight;

    private void BuildRoom()
    {
        root.ColumnDefinitions.Add(sideColumn);
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Grid.SetColumn(foldTab, 1);
        Panel.SetZIndex(foldTab, 1);
        root.Children.Add(foldTab);
        Panel.SetZIndex(side, 2);
        root.Children.Add(side);
        PlacePage(page);

        foreach (var button in new[] { chrome.Buttons.Minimize, chrome.Buttons.Zoom, chrome.Buttons.Close })
        {
            button.Width = ButtonWidth;
            button.Height = ButtonHeight;
            button.Margin = new Thickness(ButtonGap, 0, 0, 0);
        }
        chrome.Buttons.HorizontalAlignment = HorizontalAlignment.Right;
        chrome.Buttons.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumnSpan(chrome.Buttons, 2);
        Panel.SetZIndex(chrome.Buttons, 3);
        root.Children.Add(chrome.Buttons);

        root.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) Share();
        };
        PreviewMouseDown += OnPressAnywhere;
    }

    private void PlacePage(BoardPage next)
    {
        Grid.SetColumn(next, 1);
        root.Children.Insert(0, next);
        next.RoomChanged += OnRoomChanged;
        next.TitleChanged += SyncTitle;
    }

    /// Takes a page out of the window and lets it go; what was being typed is written first.
    private void LeavePage(BoardPage last)
    {
        last.RoomChanged -= OnRoomChanged;
        last.TitleChanged -= SyncTitle;
        last.Dispose();
        root.Children.Remove(last);
    }

    private void OnRoomChanged() => Share();

    private void Share()
    {
        if (!closed && root.ActualWidth > 0) Share(root.ActualWidth);
    }

    /// The widths for a window `total` wide, as they are wanted now.
    private void Share(double total)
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
        Grid.SetColumn(side, beside ? 0 : 1);
        side.Width = beside ? double.NaN : BoardWindowLayout.SideWide;
        side.HorizontalAlignment = beside ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        side.SetOver(!beside);
        side.Visibility = beside || peeking ? Visibility.Visible : Visibility.Collapsed;
        bool shown = side.Visibility == Visibility.Visible;
        foldTab.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        page.Surface.LeftReserve = beside ? 0 : BoardFoldTab.TabWidth;

        // the window's buttons stand in the middle of the board's head
        page.SetHeadRoom(ButtonsRoom);
        chrome.Buttons.Margin = new Thickness(0, (BoardHeaderBar.BarHeight - ButtonHeight) / 2, ButtonsRight, 0);
    }

    /// The side's own chevron.
    public void FoldSide()
    {
        if (!ClosePeek()) SetFolded(true);
    }

    private void UnfoldSide()
    {
        if (!shares.SideAside)
        {
            SetFolded(false);
            return;
        }
        peeking = true;
        ShowSide();
    }

    private void SetFolded(bool on)
    {
        folded = on;
        Settings.Current.BoardSideFolded = on;
        Settings.Save();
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

    /// A press beside the side that lies over the board puts it away, and one beside a board's name being typed keeps the
    /// name; the press goes on to what it was made on.
    private void OnPressAnywhere(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Visual at) return;
        side.List.EndRename(at);
        if (peeking && !at.IsDescendantOf(side)) ClosePeek();
    }

    /// QA: the tab at the left edge, or the side's chevron, pressed.
    internal void FoldSideForQa(bool fold)
    {
        if (fold) FoldSide();
        else UnfoldSide();
    }

    internal BoardWindowLayout SharesForQa => shares;
}
