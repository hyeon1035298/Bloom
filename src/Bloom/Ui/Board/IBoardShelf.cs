namespace Bloom.Ui.Board;

/// What the board list asks of the window it is in.
internal interface IBoardShelf
{
    /// The board the window shows.
    string ShownId { get; }

    /// Shows a board in this window, or brings the window that has it forward.
    void ShowBoard(string boardId);

    /// A new board, shown here and ready to be named.
    void NewBoard();

    void OpenInNewWindow(string boardId);

    void RenameBoard(string boardId, string title);

    void ExportBoard(string boardId);

    void OpenFolder(string boardId);

    /// To the trash at once; a line under the list offers to take it back.
    void DeleteBoard(string boardId);

    /// The side closed down to its tab at the window's left edge.
    void FoldSide();
}
