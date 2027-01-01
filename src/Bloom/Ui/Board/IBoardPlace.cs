using System.Windows;

namespace Bloom.Ui.Board;

/// Where a board is shown: a board window, or the launcher's board view. BoardOwners knows which place has which board.
internal interface IBoardPlace
{
    /// The window it is in, which a dialog or a question about the board belongs to.
    Window Window { get; }

    /// The board shown here with what surrounds it; null while the place shows none.
    BoardRoom? Room { get; }

    void BringForward();

    /// Whether a board that is shared or that its AI is working on goes on behind another one shown in its place
    /// (SetAside). Where it does not, the other board gets a window of its own.
    bool KeepsBehind { get; }

    /// Keeps a page that is not shown any more, its board open.
    void SetAside(BoardPage page);

    /// The page kept of a board, to be shown again; null when there is none.
    BoardPage? TakeBack(string boardId);

    /// The page of a board, shown or kept, taken out of here to go on in a window as it is; null where the board stays.
    BoardPage? GiveUp(string boardId);

    /// Closes every board here, each saved as it closes (BoardOwners.CloseAll).
    void CloseBoards();
}
