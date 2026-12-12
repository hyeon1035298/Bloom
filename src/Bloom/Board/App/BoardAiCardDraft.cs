namespace Bloom.Board.App;

/// One board_ui call the board AI is still writing, as far as its arguments have come: what it says so far and, for a
/// board card, where it will land. BoardAiDrafts keeps it until the call ends (Ended) and the tool answers.
internal sealed class BoardAiCardDraft
{
    public BoardAiCardDraft(string callId) => CallId = callId;

    /// The tool call's id within the turn.
    public string CallId { get; }

    public BoardAiDraftTarget Target { get; set; } = BoardAiDraftTarget.Unknown;

    /// The card it updates, once its surfaceId has come (null: a new card, or not yet known).
    public string? SurfaceId { get; set; }

    public string? Title { get; set; }

    public double? X { get; set; }

    public double? Y { get; set; }

    public double? W { get; set; }

    public string? FrameId { get; set; }

    /// The program text so far (it grows; the drawn tree is parsed from it as it comes).
    public string Program { get; set; } = "";

    /// Where a board card lands (BoardUiPlace.Resolve), fixed once its place arguments are known; null until then and
    /// for a chat card.
    public BoardUiSpot? Place { get; set; }

    /// All its arguments came (BoardAiToolEnd); the card waits for the tool's answer.
    public bool Ended { get; set; }

    /// The tool refused the call: no card came of it. The draft stays drawn as still being written until the agent sends
    /// the card again (the new draft takes its place) or the turn ends.
    public bool Refused { get; set; }
}
