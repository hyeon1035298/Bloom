using System;
using System.Collections.Generic;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// What one board AI turn is writing right now: the reply text so far and the live cards (board_ui calls) still being
/// written. The coordinator feeds it the runner's pieces (Apply) and the tool's answers (Close); the chat panel draws Text
/// and the chat cards, the board's draft layer the board cards. Lives as long as the turn.
internal sealed class BoardAiDrafts
{
    private readonly Func<BoardDoc> snapshot;
    private readonly List<BoardAiCardDraft> cards = [];

    /// `snapshot`: the board as it is now, for BoardUiPlace.
    public BoardAiDrafts(string boardId, Func<BoardDoc> snapshot)
    {
        BoardId = boardId;
        this.snapshot = snapshot;
    }

    public string BoardId { get; }

    /// The reply the agent is writing (from BoardAiTextDelta), emptied when the whole message comes as BoardAiText.
    public string Text { get; private set; } = "";

    /// The board_ui calls still being written or waiting for their answer, in the order they began.
    public IReadOnlyList<BoardAiCardDraft> Cards => cards;

    /// Takes one runner event. True when what is drawn changed (the coordinator raises DraftChanged).
    public bool Apply(BoardAiEvent e) => false;

    /// The tool answered `call`: the draft it came from goes (the card itself is now on the board or in the chat, or the
    /// call was refused). True when a draft went.
    public bool Close(BoardMcpUiCall call, BoardMcpUiResult result) => false;

    /// The spot the draft of `call` stands on, so the write puts the card where its draft was; null when no draft
    /// matches (the write places it itself).
    public BoardUiSpot? DraftPlaceFor(BoardMcpUiCall call) => null;
}
