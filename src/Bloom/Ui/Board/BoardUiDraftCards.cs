using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The board AI's board cards while it writes them: one LiveCardDraftView per board draft of the board's running turn
/// (BoardAiCoordinator.DraftOf), shown in the surface's BoardDraftLayer at its spot, with an edge marker while it is out
/// of sight; when the call's card lands, BoardUiCards takes the draft's view over (TakeOver). Belongs to the board
/// window, which disposes it before the live cards.
/// A change of the drafts schedules one draw (none while one waits; at most one per DrawGap); the end of the turn draws
/// at once and takes every draft away. A draft the tool refused stays as it is until the agent writes the card again or
/// the turn ends. A draft the tool answered stays until the undo notice of its batch names the card it became
/// (BoardAiUndo.ItemId): the card takes its view, takes the draft's height in the same step (so what shows does not
/// jump), and the draft goes once the board shows the card at that height.
internal sealed class BoardUiDraftCards : IDisposable
{
    /// The least time between two draws while a turn writes.
    private static readonly TimeSpan DrawGap = TimeSpan.FromMilliseconds(100);

    /// A landed card whose height has not come to the draft's after this many board snapshots shows anyway.
    private const int MaxLandingSnapshots = 3;

    /// Heights closer than this (board units) are the same.
    private const double HeightEpsilon = 1;

    private readonly BoardUiState state;
    private readonly BoardDraftLayer layer;
    private readonly BoardUiCards cards;
    private readonly Dictionary<string, Draft> drafts = new(StringComparer.Ordinal);
    private readonly DispatcherTimer gap;
    private readonly Stopwatch sinceDraw = new();
    private int queued;
    private int made;
    private bool disposed;

    public BoardUiDraftCards(BoardUiState state, BoardDraftLayer layer, BoardUiCards cards)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(cards);
        this.state = state;
        this.layer = layer;
        this.cards = cards;
        gap = new DispatcherTimer(DispatcherPriority.Normal, layer.Dispatcher);
        gap.Tick += OnGap;
        layer.Sight = SightOnSurface;
        state.Manager.Ai.DraftChanged += OnDraftChanged;
        state.Manager.Ai.UndoAvailable += OnUndo;
        state.SnapshotChanged += OnSnapshot;
        state.UiModeChanged += layer.RefreshMarks;
        layer.SizeChanged += OnLayerSized;
        Theme.Changed += Restyle;
        UiStyle.Changed += Restyle;
        OnDraftChanged(state.BoardId); // a turn may be writing already
    }

    /// The draft cards shown now, by tool call id.
    public IReadOnlyCollection<string> CallIds => drafts.Keys;

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        gap.Stop();
        gap.Tick -= OnGap;
        state.Manager.Ai.DraftChanged -= OnDraftChanged;
        state.Manager.Ai.UndoAvailable -= OnUndo;
        state.SnapshotChanged -= OnSnapshot;
        state.UiModeChanged -= layer.RefreshMarks;
        layer.SizeChanged -= OnLayerSized;
        Theme.Changed -= Restyle;
        UiStyle.Changed -= Restyle;
        foreach (var draft in drafts.Values.ToList()) Drop(draft);
        layer.Sight = null;
    }

    /// Any thread: one draw is scheduled unless one already is.
    private void OnDraftChanged(string boardId)
    {
        if (disposed || boardId != state.BoardId || Interlocked.Exchange(ref queued, 1) == 1) return;
        _ = layer.Dispatcher.BeginInvoke(Schedule, DispatcherPriority.Normal);
    }

    /// Draws now, or when DrawGap has passed since the last draw; at once when the turn has ended.
    private void Schedule()
    {
        if (disposed) return;
        var wait = DrawGap - sinceDraw.Elapsed;
        if (sinceDraw.IsRunning && wait > TimeSpan.Zero && state.Manager.Ai.DraftOf(state.BoardId) is not null)
        {
            gap.Interval = wait;
            gap.Start();
            return;
        }
        Draw();
    }

    private void OnGap(object? sender, EventArgs e)
    {
        gap.Stop();
        Draw();
    }

    private void Draw()
    {
        Volatile.Write(ref queued, 0);
        sinceDraw.Restart();
        Sync();
    }

    /// The layer holds a draft card for each board draft with a spot, fed the program so far. A draft that left the
    /// list unrefused while the turn runs was answered: it waits for its card (Land).
    private void Sync()
    {
        if (disposed) return;
        var turn = state.Manager.Ai.DraftOf(state.BoardId);
        var now = turn?.Cards ?? [];
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in now)
        {
            listed.Add(d.CallId);
            if (SpotOf(d) is not { } spot) continue;
            shown.Add(d.CallId);
            if (!drafts.TryGetValue(d.CallId, out var draft))
            {
                draft = new Draft(d.CallId, new LiveCardDraftView(cards.Kit), made++);
                drafts[d.CallId] = draft;
                layer.Put(d.CallId, draft.View);
            }
            draft.Spot = spot;
            draft.Refused = d.Refused;
            draft.View.Feed(d.Title ?? "", d.Program);
            layer.Place(d.CallId, new Point(spot.X, spot.Y), spot.W, d.Title ?? "");
        }
        foreach (var draft in drafts.Values.ToList())
        {
            if (draft.LandedAs is not null || shown.Contains(draft.CallId)) continue;
            bool answered = turn is not null && !listed.Contains(draft.CallId) && !draft.Refused;
            if (!answered) Drop(draft);
        }
    }

    /// Where draft `d` stands when it is drawn on the board: a new board card with its spot, the frame it goes in still
    /// on the board. Null for any other draft.
    private BoardUiSpot? SpotOf(BoardAiCardDraft d)
    {
        if (d is not { Target: BoardAiDraftTarget.Board, SurfaceId: null, Place: { } spot }) return null;
        return spot.FrameId is not { } frame || state.Doc.Frames.Exists(f => f.Id == frame) ? spot : null;
    }

    /// Any thread: the turn's batch placed a live card; on this window's thread its draft lands.
    private void OnUndo(BoardAiUndo undo)
    {
        if (disposed || undo.BoardId != state.BoardId || undo.ItemId is not { } itemId) return;
        _ = layer.Dispatcher.BeginInvoke(() => Land(itemId), DispatcherPriority.Normal);
    }

    /// Card `itemId` is the one an answered draft became: the draft standing on its spot, else the oldest answered one.
    /// The card takes the draft's view and height; the draft card keeps its size until it goes.
    private void Land(string itemId)
    {
        if (disposed) return;
        var open = new HashSet<string>((state.Manager.Ai.DraftOf(state.BoardId)?.Cards ?? []).Select(d => d.CallId), StringComparer.Ordinal);
        var answered = drafts.Values.Where(d => d.LandedAs is null && !d.Refused && !open.Contains(d.CallId)).OrderBy(d => d.Order).ToList();
        if (answered.Count == 0) return;
        var item = Placed(itemId);
        var draft = (item is null ? null : answered.Find(d => d.Spot is { } s && Math.Abs(s.X - item.X) < HeightEpsilon && Math.Abs(s.Y - item.Y) < HeightEpsilon)) ?? answered[0];
        draft.Body = layer.BodyHeight(draft.CallId);
        layer.Hold(draft.CallId);
        if (!cards.TakeOver(itemId, draft.View))
        {
            Drop(draft);
            return;
        }
        draft.LandedAs = itemId;
        Settle(draft);
    }

    /// The board as this window has it changed: a landed draft goes once its card shows at its height; a draft whose
    /// frame was deleted goes at the next draw.
    private void OnSnapshot()
    {
        if (disposed || drafts.Count == 0) return;
        foreach (var draft in drafts.Values.Where(d => d.LandedAs is not null).ToList()) Settle(draft);
        OnDraftChanged(state.BoardId);
    }

    /// A landed draft and its card: the card takes the draft's height once the board has it; the draft goes after the
    /// draw that shows the card at that height (or after MaxLandingSnapshots snapshots, or when the card is gone).
    private void Settle(Draft draft)
    {
        if (draft.Leaving || draft.LandedAs is not { } itemId) return;
        if (state.FindLiveItem(itemId) is not { } item)
        {
            if (state.Manager.Ai.DraftOf(state.BoardId) is null) Leave(draft); // taken back meanwhile
            return;
        }
        double height = draft.Body + BoardPlacement.CardHeader;
        if (!draft.Fitted)
        {
            draft.Fitted = true;
            cards.Fit(itemId, draft.Body);
        }
        if (Math.Abs(item.H - height) < HeightEpsilon || ++draft.Snapshots >= MaxLandingSnapshots) Leave(draft);
    }

    /// Goes after the surface has drawn what this snapshot holds (the board's draw runs at a higher priority).
    private void Leave(Draft draft)
    {
        draft.Leaving = true;
        _ = layer.Dispatcher.BeginInvoke(() =>
        {
            if (drafts.TryGetValue(draft.CallId, out var still) && ReferenceEquals(still, draft)) Drop(draft);
        }, DispatcherPriority.Background);
    }

    private void Drop(Draft draft)
    {
        drafts.Remove(draft.CallId);
        layer.Remove(draft.CallId);
        draft.View.Dispose();
    }

    /// The card `itemId` as the board stands now (the window's snapshot may not have it yet).
    private BoardItem? Placed(string itemId)
    {
        if (state.FindLiveItem(itemId) is { } item) return item;
        try
        {
            return state.Manager.Snapshot(state.BoardId).Items.Find(i => i.Id == itemId && i.DeletedAt is null);
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// The part of the board in sight (left of the chat while it is open) in the surface's pixels.
    private Rect SightOnSurface() => state.Viewport.WorldToScreen(BoardPanelKit.Sight(state, layer));

    private void OnLayerSized(object sender, SizeChangedEventArgs e) => layer.RefreshMarks();

    private void Restyle()
    {
        if (disposed) return;
        foreach (var draft in drafts.Values.Where(d => d.LandedAs is null)) draft.View.View.Restyle();
        layer.Restyle();
    }

    /// One draft card: its tool call, its view, where it stands, and how its landing goes.
    private sealed class Draft(string callId, LiveCardDraftView view, int order)
    {
        public string CallId { get; } = callId;

        public LiveCardDraftView View { get; } = view;

        /// The order the drafts were first shown in.
        public int Order { get; } = order;

        public BoardUiSpot? Spot { get; set; }

        public bool Refused { get; set; }

        /// The card it became (null while it is written or waits for its answer).
        public string? LandedAs { get; set; }

        /// Its body's height when it landed (board units).
        public double Body { get; set; }

        public bool Fitted { get; set; }

        public int Snapshots { get; set; }

        public bool Leaving { get; set; }
    }
}
