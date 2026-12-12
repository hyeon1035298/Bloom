using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// What one board AI turn is writing right now: the reply text so far and the live cards (board_ui calls) still being
/// written. The coordinator feeds it the runner's pieces (Apply, on the runner's thread) and the tool's answers (Close,
/// on the board MCP's); the chat panel draws Text and the chat cards, the board's draft layer the board cards, reading
/// copies (any thread). Lives as long as the turn.
internal sealed class BoardAiDrafts
{
    private const string SurfaceIdKey = "surfaceId";
    private const string TargetKey = "target";
    private const string TitleKey = "title";
    private const string XKey = "x";
    private const string YKey = "y";
    private const string WKey = "w";
    private const string FrameIdKey = "frameId";
    private const string ProgramKey = "program";

    private readonly Func<BoardDoc> snapshot;
    private readonly object gate = new();
    private readonly StringBuilder text = new();
    private readonly List<Writing> cards = [];

    /// `snapshot`: the board as it is now, for BoardUiPlace.
    public BoardAiDrafts(string boardId, Func<BoardDoc> snapshot)
    {
        BoardId = boardId;
        this.snapshot = snapshot;
    }

    public string BoardId { get; }

    /// The reply the agent is writing (from BoardAiTextDelta), emptied when the whole message comes as BoardAiText.
    public string Text
    {
        get
        {
            lock (gate) return text.ToString();
        }
    }

    /// The board_ui calls still being written or waiting for their answer, in the order they began, as copies. One the
    /// tool refused stays (Refused) until the agent's next call of the same target takes its place or the turn ends.
    /// A draft with a SurfaceId rewrites a card that exists and is not previewed; a board draft is drawn once it has a
    /// Place, a chat draft (Target Chat or Unknown) once its Program has begun.
    public IReadOnlyList<BoardAiCardDraft> Cards
    {
        get
        {
            lock (gate) return cards.Select(w => Copy(w.Draft)).ToArray();
        }
    }

    /// Takes one runner event. True when what is drawn changed (the coordinator raises DraftChanged).
    public bool Apply(BoardAiEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        bool changed;
        Writing? touched;
        lock (gate)
        {
            changed = Take(e, out touched);
            if (touched is null) return changed;
            if (touched is { ProgramBegun: true, Draft: { SurfaceId: null, Refused: false, Target: not BoardAiDraftTarget.Board } } && TakeRefused(touched, board: false) is not null)
                changed = true;
            if (!NeedsPlace(touched)) return changed;
            if (TakeRefused(touched, board: true) is { } refused)
            {
                changed = true;
                if (Inherit(touched, refused)) return true;
            }
        }
        return Place(touched) || changed;
    }

    /// The tool answered `call`: the draft it came from goes (the card itself is now on the board or in the chat), or,
    /// refused, stays as Refused. Drafts are paired with calls in order (the tools run in the order they were written),
    /// checked by their content; an older draft still open then never reached the tool (the policy turned it away before)
    /// and counts as refused. True when a draft changed. Calls of agents from outside have no draft.
    public bool Close(BoardMcpUiCall call, BoardMcpUiResult result)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(result);
        if (!call.BoardAi) return false;
        lock (gate)
        {
            int k = cards.FindIndex(w => IsOpen(w) && Matches(w.Draft, call));
            if (k < 0) k = cards.FindIndex(IsOpen); // a piece misread: the order still pairs them
            if (k < 0) return false;
            var answered = cards[k];
            foreach (var skipped in cards.Take(k).Where(IsOpen).ToList()) Refuse(skipped);
            if (result.Errors.Count > 0) Refuse(answered);
            else cards.Remove(answered);
            return true;
        }
    }

    /// The spot the draft of `call` stands on, so the write puts the card where its draft was; null when no draft
    /// matches (the write places it itself).
    public BoardUiSpot? DraftPlaceFor(BoardMcpUiCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        if (!call.BoardAi || call.Target != BoardMcpUiCall.TargetBoard || call.SurfaceId is not null) return null;
        lock (gate) return cards.Find(w => IsOpen(w) && Matches(w.Draft, call))?.Draft.Place;
    }

    /// Applies `e` to the reply or its card's draft; `touched` is the card's.
    private bool Take(BoardAiEvent e, out Writing? touched)
    {
        touched = null;
        switch (e)
        {
            case BoardAiTextDelta delta:
                text.Append(delta.Text);
                return delta.Text.Length > 0;
            case BoardAiText:
                if (text.Length == 0) return false;
                text.Clear(); // the whole message is the record now
                return true;
            case BoardAiToolStart start when start.Tool == BoardMcpPolicy.UiTool && Find(start.CallId) is null:
                cards.Add(new Writing(new BoardAiCardDraft(start.CallId)));
                return false; // nothing to draw before its arguments
            case BoardAiToolInputDelta piece when Find(piece.CallId) is { Draft.Ended: false } writing:
                writing.Json.Append(piece.Json);
                touched = writing;
                return Read(writing);
            case BoardAiToolEnd end when Find(end.CallId) is { Draft.Ended: false } writing:
                writing.Draft.Ended = true;
                touched = writing;
                bool changed = Read(writing);
                if (writing.Draft.Target != BoardAiDraftTarget.Unknown) return changed;
                writing.Draft.Target = BoardAiDraftTarget.Chat; // no target given: the board AI's card goes to its chat
                return true;
            default:
                return false;
        }
    }

    /// Reads the draft's fields from its arguments so far; true when one changed. While the program's string is open no
    /// other key can come, so only the program is read then.
    private static bool Read(Writing writing)
    {
        var d = writing.Draft;
        var before = (d.Target, d.SurfaceId, d.Title, d.Program, d.X, d.Y, d.W, d.FrameId);
        string json = writing.Json.ToString();
        var program = PartialJsonField.String(json, ProgramKey);
        if (program is not { Closed: false })
        {
            d.SurfaceId = Whole(json, SurfaceIdKey);
            d.Target = Whole(json, TargetKey) switch
            {
                BoardMcpUiCall.TargetBoard => BoardAiDraftTarget.Board,
                BoardMcpUiCall.TargetChat => BoardAiDraftTarget.Chat,
                _ => d.Target, // not yet (a target once read stays)
            };
            d.Title = PartialJsonField.String(json, TitleKey)?.Value ?? d.Title;
            d.X = PartialJsonField.Number(json, XKey);
            d.Y = PartialJsonField.Number(json, YKey);
            d.W = PartialJsonField.Number(json, WKey);
            d.FrameId = Whole(json, FrameIdKey);
        }
        d.Program = program?.Value ?? "";
        writing.ProgramBegun = program is not null;
        return before != (d.Target, d.SurfaceId, d.Title, d.Program, d.X, d.Y, d.W, d.FrameId);
    }

    /// A string field once its closing quote came, null while it is coming or when it is empty.
    private static string? Whole(string json, string key) => PartialJsonField.String(json, key) is { Closed: true, Value.Length: > 0 } s ? s.Value : null;

    /// A new board card whose program has begun gets its spot then (the place arguments come before the program), and
    /// again if one of them comes late.
    private static bool NeedsPlace(Writing w) =>
        w.Draft is { Target: BoardAiDraftTarget.Board, SurfaceId: null, Refused: false } && w.ProgramBegun && (!w.Placed || w.PlacedWith != Args(w));

    /// The agent writes the card again after the tool refused it: the new draft `w` takes the place of the oldest refused
    /// one of the same kind (a board card or a chat card), which goes. Null when there is none.
    private Writing? TakeRefused(Writing w, bool board)
    {
        if (cards.Find(r => r != w && r.Draft.Refused && (r.Draft.Target == BoardAiDraftTarget.Board) == board) is not { } refused) return null;
        cards.Remove(refused);
        return refused;
    }

    /// A board draft written again for the same spot stands where the refused one stood. True when it took the spot
    /// (nothing to resolve).
    private static bool Inherit(Writing w, Writing refused)
    {
        if (!refused.Placed || refused.PlacedWith != Args(w) || refused.Draft.Place is null) return false;
        w.Draft.Place = refused.Draft.Place;
        w.PlacedWith = Args(w);
        w.Placed = true;
        return true;
    }

    /// Resolves the draft's spot on the board as it is now, the other drafts' spots counting as taken. The snapshot is
    /// taken outside the lock: the write asks DraftPlaceFor while it may hold the board. True when the spot changed.
    private bool Place(Writing w)
    {
        PlaceArgs args;
        lock (gate) args = Args(w);
        BoardDoc doc;
        try
        {
            doc = snapshot();
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return false; // the board is closing: the turn and its drafts end with it
        }
        lock (gate)
        {
            if (!cards.Contains(w) || Args(w) != args) return false; // answered or changed meanwhile: the next piece places it
            var held = cards.Where(o => o != w && o.Draft.Place is not null).Select(o => o.Draft.Place!).ToList();
            var before = w.Draft.Place;
            w.Draft.Place = BoardUiPlace.Resolve(doc, args.X, args.Y, args.W, args.FrameId, held);
            w.PlacedWith = args;
            w.Placed = true;
            return w.Draft.Place != before;
        }
    }

    /// Refused: a draft that was drawn stays drawn (its card is still being written, as the agent may send it again);
    /// one that drew nothing goes.
    private void Refuse(Writing w)
    {
        bool drawn = w.Draft.SurfaceId is null && (w.Draft.Place is not null || (w.Draft.Target != BoardAiDraftTarget.Board && w.Draft.Program.Length > 0));
        if (drawn) w.Draft.Refused = true;
        else cards.Remove(w);
    }

    /// Whether the draft is waiting to be paired with its call.
    private static bool IsOpen(Writing w) => !w.Draft.Refused;

    /// Whether `call` can be the one `d` was written as. The call's program may be ahead of the draft (the tool can run
    /// before the runner has read the last pieces), never different.
    private static bool Matches(BoardAiCardDraft d, BoardMcpUiCall call) =>
        d.SurfaceId == call.SurfaceId
        && (d.Target == BoardAiDraftTarget.Unknown || call.Target == (d.Target == BoardAiDraftTarget.Board ? BoardMcpUiCall.TargetBoard : BoardMcpUiCall.TargetChat))
        && (call.Program ?? "").StartsWith(d.Program, StringComparison.Ordinal);

    private Writing? Find(string callId) => cards.Find(w => w.Draft.CallId == callId);

    private static PlaceArgs Args(Writing w) => new(w.Draft.X, w.Draft.Y, w.Draft.W, w.Draft.FrameId);

    private static BoardAiCardDraft Copy(BoardAiCardDraft d) => new(d.CallId)
    {
        Target = d.Target,
        SurfaceId = d.SurfaceId,
        Title = d.Title,
        X = d.X,
        Y = d.Y,
        W = d.W,
        FrameId = d.FrameId,
        Program = d.Program,
        Place = d.Place,
        Ended = d.Ended,
        Refused = d.Refused,
    };

    /// The place arguments a spot was resolved with.
    private readonly record struct PlaceArgs(double? X, double? Y, double? W, string? FrameId);

    /// One card draft and the arguments' text it is read from.
    private sealed class Writing(BoardAiCardDraft draft)
    {
        public BoardAiCardDraft Draft { get; } = draft;

        public StringBuilder Json { get; } = new();

        /// The program's value has begun (its opening quote came).
        public bool ProgramBegun { get; set; }

        /// Its spot was resolved (Place may still be null: an unknown frame), with PlacedWith.
        public bool Placed { get; set; }

        public PlaceArgs PlacedWith { get; set; }
    }
}
