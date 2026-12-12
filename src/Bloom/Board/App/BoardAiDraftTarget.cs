namespace Bloom.Board.App;

/// Where a live card the board AI is writing goes, as far as its arguments have said.
internal enum BoardAiDraftTarget
{
    /// target has not come yet (or is not finished): drawn in the chat meanwhile.
    Unknown,

    /// A card in the AI's chat.
    Chat,

    /// A new card on the board, drawn as a draft card where it will land.
    Board,
}
