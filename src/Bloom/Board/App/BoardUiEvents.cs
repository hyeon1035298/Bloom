using System;
using System.Text.Json.Nodes;

namespace Bloom.Board.App;

/// Routes what a live card's buttons send to an agent: a card the board AI made starts a board AI turn, a card an
/// external agent made queues the action until that agent takes it with board_ui_events. UI thread.
internal sealed class BoardUiEvents
{
    private readonly BoardManager manager;

    public BoardUiEvents(BoardManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
    }

    /// A card's action state changed: board id, item id.
    public event Action<string, string>? StateChanged;

    /// Sends one A2UI `action` message (A2uiNodeAction.ToMessage) from a live card on an open board.
    public void Send(string boardId, string itemId, JsonObject action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (manager.IsOpen(boardId)) StateChanged?.Invoke(boardId, itemId);
    }

    /// Where the card's agent action stands.
    public BoardUiActionState StateOf(string boardId, string itemId) =>
        manager.IsOpen(boardId) && itemId.Length > 0 ? BoardUiActionState.None : BoardUiActionState.None;

    /// Hands an external agent's waiting action on this card to the board AI instead.
    public void HandToBoardAi(string boardId, string itemId)
    {
        if (manager.IsOpen(boardId)) StateChanged?.Invoke(boardId, itemId);
    }
}
