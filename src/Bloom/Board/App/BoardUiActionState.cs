namespace Bloom.Board.App;

/// Where a live card's agent action stands.
internal enum BoardUiActionState
{
    /// Nothing pending: the card's agent buttons can be pressed.
    None,

    /// A card an external agent made: the action is queued until that agent takes it with board_ui_events.
    Waiting,

    /// The board AI is answering on this board: agent buttons on the board are locked until its turn ends.
    Running,
}
