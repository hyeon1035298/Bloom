namespace Bloom.Ui.Board;

/// The AI tab while a turn writes: the reply so far as a growing bubble and the chat cards it is writing as drafts
/// (BoardAiCoordinator.DraftOf), each replaced by the real message or card when it lands.
internal sealed partial class BoardChatPanel
{
    /// What the board's turn is writing changed (any thread). Nothing is drawn yet.
    private void OnAiDraft(string changedBoardId)
    {
    }
}
