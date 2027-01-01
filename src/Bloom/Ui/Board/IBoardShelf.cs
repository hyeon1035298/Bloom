namespace Bloom.Ui.Board;

/// What the board list and the head's menu ask of the room they are in.
internal interface IBoardShelf
{
    /// The board shown.
    string ShownId { get; }

    /// Shows a board in the last one's place, or brings the window that has it forward.
    void ShowBoard(string boardId);

    /// A new board, shown here and ready to be named.
    void NewBoard();

    void OpenInNewWindow(string boardId);

    void RenameBoard(string boardId, string title);

    void ExportBoard(string boardId);

    /// A board from a file the user picks, shown here.
    void ImportBoard();

    void OpenFolder(string boardId);

    /// To the trash at once; a line under the list offers to take it back.
    void DeleteBoard(string boardId);

    /// The side closed down to its tab at the room's left edge.
    void FoldSide();
}
