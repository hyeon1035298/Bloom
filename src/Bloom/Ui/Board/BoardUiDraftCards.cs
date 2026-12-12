using System;

namespace Bloom.Ui.Board;

/// The board AI's board cards while it writes them: one LiveCardDraftView per board draft of the board's running turn
/// (BoardAiCoordinator.DraftOf), shown in the surface's BoardDraftLayer at its spot, with an edge marker while it is out
/// of sight; when the call's card lands, BoardUiCards takes the draft's view over (TakeOver). Belongs to the board
/// window, which disposes it before the live cards.
internal sealed class BoardUiDraftCards : IDisposable
{
    private readonly BoardUiState state;
    private readonly BoardDraftLayer layer;
    private readonly BoardUiCards cards;

    public BoardUiDraftCards(BoardUiState state, BoardDraftLayer layer, BoardUiCards cards)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(cards);
        this.state = state;
        this.layer = layer;
        this.cards = cards;
    }

    public void Dispose()
    {
    }
}
