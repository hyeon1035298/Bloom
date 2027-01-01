using System.Windows;
using System.Windows.Input;

namespace Bloom.Ui.Board;

/// The right-click menu: what is under the pointer is selected the way a left click on it would (a card already in the
/// selection keeps it), then BoardContextMenu opens for it. Any tool; never during a drag (OnMouseUp checks).
internal sealed partial class WpfBoardSurface
{
    private BoardContextMenu? contextMenu;

    private BoardContextMenu ContextMenuFor => contextMenu ??= new BoardContextMenu(state);

    /// The menu's keys while it is open (BoardWindow passes its keys here before its own shortcuts).
    internal bool HandleMenuKey(Key key) => contextMenu is { IsOpen: true } menu && menu.HandleKey(key);

    /// Hit in the order a left press tries: a pin comment (drawn over the cards), a card, a frame's title strip, a stroke
    /// or stamp, the board.
    private void OpenContextMenu(Point screen)
    {
        Point world = ScreenToWorld(screen);
        var menu = ContextMenuFor;
        if (state.ShowMarkup && HitComment(screen) is { } comment)
        {
            selectedMarkup = null;
            state.SelectComment(comment.Id);
            menu.OpenForDelete(DeleteSelection);
        }
        else if (HitItem(world) is { } card)
        {
            selectedMarkup = null;
            if (!state.SelectedItemIds.Contains(card.Id)) state.SetSelection([card.Id], card.Id);
            menu.OpenForCards(new BoardContextMenu.CardActions(DeleteSelection, BeginConnect, ids => _ = SaveCardsImageAsync(ids)));
        }
        else if (HitFrameTitle(world) is { } frame)
        {
            state.SelectFrame(frame.Id);
            menu.OpenForDelete(DeleteSelection, rename: () => state.RequestEditFrame(frame.Id));
        }
        else if (state.ShowMarkup && HitMarkup(world) is { } mark)
        {
            SelectMarkup(mark);
            menu.OpenForDelete(DeleteSelection);
        }
        else
            menu.OpenForBoard(world, CanPaste(), at => Paste(at));
        RequestOverlay();
    }

    private void CloseContextMenu() => contextMenu?.Close();
}
