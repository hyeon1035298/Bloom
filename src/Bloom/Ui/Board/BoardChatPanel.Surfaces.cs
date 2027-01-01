using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.OpenUi;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The AI tab's live cards: a line of the board AI's that points to a surface (BoardUiChatStore.SurfaceIdOf) holds a
/// slot, filled with a plane around a LiveCardView of the surface's file while it lives in the chat, or with one
/// line (보드로 보냄 and 카드로 이동) once it moved to the board. Input writes the file (BoardUiChatStore.WriteState: this
/// PC only, never the board's undo); an agent button starts a board AI turn (BoardUiEvents.SendFromChat) and every agent
/// button here is locked while one runs on the board. The views outlive a redraw of the feed (a new width, a new
/// theme) so what is typed stays; they go with the pane.
internal sealed partial class BoardChatPanel
{
    private const double MinSurfaceWidth = 240;

    /// Around a live card's view on its plane: the plane gives the room, the title line sits right above.
    private static readonly Thickness SurfaceViewPadding = new(0, 0, 0, 1);

    private readonly Dictionary<string, ChatSurface> surfaces = new(StringComparer.Ordinal);

    /// The live card each AI batch of this conversation placed on the board, by batch id.
    private readonly Dictionary<string, string> placedCards = new(StringComparer.Ordinal);
    private readonly BoardLodCache? pictures;
    private LiveCardKit? surfaceKit;

    /// What the chat's live cards draw with, made with the first of them; QA swaps its Shell for a recorder.
    internal LiveCardKit SurfaceKit => surfaceKit ??= new LiveCardKit();

    /// Writes what is typed in the chat's live cards and not written yet (the window is closing).
    public void FlushSurfaces()
    {
        foreach (var entry in surfaces.Values.ToList()) entry.View?.Flush();
    }

    /// QA: the view of a surface while it lives in the chat.
    internal LiveCardView? SurfaceViewForQa(string surfaceId) => surfaces.TryGetValue(surfaceId, out var entry) ? entry.View : null;

    /// QA: the slot of a surface's line, and what it holds (live, moved with its card on the board or not, gone).
    internal (FrameworkElement? Slot, string Shape) SurfaceForQa(string surfaceId) =>
        surfaces.TryGetValue(surfaceId, out var entry) ? (entry.Slot, entry.Shape) : (null, "");

    /// The slot of the line that points to `surfaceId`, filled for the chat as it stands.
    private Border SurfaceSlot(string surfaceId)
    {
        if (!surfaces.TryGetValue(surfaceId, out var entry))
        {
            entry = new ChatSurface(surfaceId);
            surfaces[surfaceId] = entry;
            Load(entry);
        }
        if (entry.Slot.Parent is Panel old) old.Children.Remove(entry.Slot);
        Fill(entry);
        return entry.Slot;
    }

    /// Reads the surface's file again: a live one shown in its view (made on first need, in place when only its state
    /// changed), a moved or removed one left with no view.
    private void Load(ChatSurface entry)
    {
        var kept = state.Manager.UiChat.Find(boardId, entry.SurfaceId);
        entry.Kept = kept;
        if (kept is not { Moved: false })
        {
            if (entry.View is { } gone)
            {
                Detach(gone);
                gone.Dispose();
                entry.View = null;
                entry.Key = "";
            }
            return;
        }
        if (entry.View is null)
        {
            entry.View = NewSurfaceView(entry.SurfaceId);
            entry.View.SetAgentState(state.Manager.UiEvents.ChatStateOf(boardId));
        }
        string pictureKey = string.Join('\n', kept.Images.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
        string key = string.Join('\n', kept.Library, kept.Program, kept.State?.GetRawText(), pictureKey);
        if (key == entry.Key) return;
        bool redraw = entry.Key.Length > 0 && pictureKey != entry.Pictures;
        entry.Key = key;
        entry.Pictures = pictureKey;
        entry.View.Show(BoardUiPrograms.Open(kept.Program ?? "", kept.State), redraw: redraw);
    }

    /// A surface the turn just wrote takes the view its draft drew (BoardChatPanel.Streaming), so the bubble does not blink.
    private LiveCardView NewSurfaceView(string surfaceId)
    {
        var view = TakeDraftView(surfaceId) ?? new LiveCardView(SurfaceKit);
        view.UsePictures(url => SurfacePicture(surfaceId, url));
        view.Padding = SurfaceViewPadding;
        view.StateWritten += written => WriteSurface(surfaceId, written);
        view.AgentAction += e => SendSurfaceAction(surfaceId, e);
        return view;
    }

    /// What the slot holds: the bubble for a live surface, the moved line (which changes as its card leaves the board or
    /// comes back), or nothing for a surface the AI removed.
    private string ShapeOf(ChatSurface entry) => entry.Kept switch
    {
        null => "gone",
        { Moved: true } moved => state.FindLiveItem(moved.MovedToItemId) is null ? "moved, card deleted" : "moved",
        { } live => "live " + live.Title,
    };

    /// The slot filled anew (the view taken out of the plane it was on, which is dropped).
    private void Fill(ChatSurface entry)
    {
        entry.Shape = ShapeOf(entry);
        if (entry.View is { } view) Detach(view);
        entry.Slot.Child = entry.Kept switch
        {
            null => null,
            { Moved: true } moved => MovedLine(moved),
            { } live when entry.View is { } shown => LiveRow(entry.SurfaceId, live, shown),
            _ => null,
        };
    }

    private static void Detach(FrameworkElement view)
    {
        if (view.Parent is Panel panel) panel.Children.Remove(view);
        else if (view.Parent is Decorator decorator) decorator.Child = null;
    }

    /// The live card across the row, its title line the handle that drags it onto the board, its 보드로 보내기 button over
    /// the line's end.
    private Grid LiveRow(string surfaceId, BoardUiChatSurface kept, LiveCardView view)
    {
        var handle = BoardChatLook.CardTitle(BoardChatLook.CardName(TitleOf(kept.Title)), BoardPanelKit.Pill(Tr("라이브", "Live"), Theme.P.Text, Theme.P.Tile));
        var body = new StackPanel();
        body.Children.Add(handle);
        body.Children.Add(view);
        var payload = new BoardChatDragPayload(BoardAiCoordinator.UiMessagePrefix + surfaceId, "AI", kept.Title, FromAi: true, SurfaceId: surfaceId, SourceBoardId: boardId);
        MakeDraggable(handle, payload);
        return Sendable(BoardChatLook.Card(body, roomWidth), payload, mine: false, top: 6, right: 10);
    }

    /// A surface sent to the board: one line, its title, 보드로 보냄 and 카드로 이동 (the card selected and brought into
    /// sight), or a plain note once that card is no longer on the board.
    private StackPanel MovedLine(BoardUiChatSurface kept)
    {
        if (kept.MovedToItemId is not { } cardId || state.FindLiveItem(cardId) is null)
            return BoardChatLook.Notice(G.Board, Tr("보드로 보낸 카드가 삭제되었습니다.", "The card sent to the board was deleted."), []);
        return BoardChatLook.Notice(G.Board, (kept.Title + " " + Tr("보드로 보냄", "Sent to board")).TrimStart(), [GoToCard(cardId)]);
    }

    /// 카드로 이동: the card selected and brought into sight, as a press on a card a message names does.
    private SmoothBorder GoToCard(string cardId)
    {
        string label = Tr("카드로 이동", "Go to the card");
        return BoardChatLook.Link(label, label, () => state.RequestFocusItem(cardId));
    }

    /// The live card an AI batch placed on the board (null when it placed none), for its undo notice's 카드로 이동.
    private static string? PlacedCardOf(BoardAiUndo e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.ItemId;
    }

    /// QA: tells the panel that batch `batchId` placed card `itemId`, as the undo notice will.
    internal void PlacedCardForQa(string batchId, string itemId)
    {
        placedCards[batchId] = itemId;
        Render(ai, keepPlace: true);
    }

    /// The live card an undo notice's batch placed, while it is still on the board.
    private string? PlacedCard(BoardChatMessage notice) =>
        BoardAiCoordinator.BatchIdOf(notice) is { } batch && placedCards.TryGetValue(batch, out string? cardId) && state.FindLiveItem(cardId) is not null
            ? cardId
            : null;

    /// 보드로 보내기 of a live card: what is typed in it written first, then the card made at the free place in sight
    /// nearest the middle of the board in sight (at the middle itself when there is none), selected.
    private void SendSurfaceToBoard(string surfaceId)
    {
        FlushSurface(surfaceId);
        const double W = BoardUiSurfaces.DefaultWidth;
        // the card is as tall as the bubble's content at the least (it is wider, and pads a little more)
        double shown = surfaces.TryGetValue(surfaceId, out var entry) ? entry.View?.ActualHeight ?? 0 : 0;
        double h = Math.Max(BoardUiSurfaces.DefaultHeight, shown + BoardPlacement.CardHeader + BoardPlacement.Gap);
        // in sight means clear of the bottom row too, which floats over the board's foot
        Rect sight = BoardPanelKit.Sight(state);
        sight.Height = Math.Max(0, sight.Height - (BoardToolRow.BottomReserve / state.Viewport.Zoom));
        Point near = BoardPanelKit.SendTarget(state, sendCount++);
        var (x, y) = BoardPlacement.FreeNear(state.Doc, (sight.X, sight.Y, sight.Width, sight.Height), W, h) ?? (near.X, near.Y);
        if (state.MoveChatSurfaceAt(surfaceId, x, y) is null)
            Note(ai, Tr("보드로 보내지 못했습니다. 다시 시도하세요.", "Could not send it to the board. Please try again."));
    }

    private void FlushSurface(string surfaceId)
    {
        if (surfaces.TryGetValue(surfaceId, out var entry)) entry.View?.Flush();
    }

    /// Input in a bubble: the surface's file takes the whole new state (its Changed shows it back).
    private void WriteSurface(string surfaceId, JsonObject written)
    {
        try
        {
            if (!state.Manager.UiChat.WriteState(boardId, surfaceId, written)) Log.Write("[live card] the chat surface refused a write");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException or KeyNotFoundException)
        {
            Log.Error("live card chat write", e);
        }
    }

    private void SendSurfaceAction(string surfaceId, OpenUiEvent e)
    {
        if (disposed) return;
        state.Manager.UiEvents.SendFromChat(boardId, surfaceId, e);
        SyncSurfaceAgents();
    }

    private ImageSource? SurfacePicture(string surfaceId, string url) =>
        surfaces.TryGetValue(surfaceId, out var entry) ? BoardUiCards.Picture(pictures, state.BoardDir, entry.Kept?.Images, url) : null;

    /// Every agent button here locked while a board AI turn runs on the board.
    private void SyncSurfaceAgents()
    {
        if (disposed) return;
        var now = state.Manager.UiEvents.ChatStateOf(boardId);
        foreach (var entry in surfaces.Values) entry.View?.SetAgentState(now);
    }

    private void RestyleSurfaces()
    {
        foreach (var entry in surfaces.Values) entry.View?.Restyle();
    }

    /// The views written and let go (the pane closing, the AI conversation cleared).
    private void DisposeSurfaces()
    {
        foreach (var entry in surfaces.Values)
        {
            if (entry.View is not { } view) continue;
            view.Flush();
            view.Dispose();
        }
        surfaces.Clear();
    }

    /// A surface's file changed (made, written, moved, removed; from here or from the AI's turn): its line follows. A
    /// write from a bubble comes back on this thread and is shown at once, as the view expects of its owner.
    private void OnUiChatChanged(BoardUiChatChanged e)
    {
        if (e.BoardId != boardId) return;
        string surfaceId = e.SurfaceId;
        if (!Dispatcher.CheckAccess())
        {
            Post(() => Reload(surfaceId));
            return;
        }
        if (!disposed) Reload(surfaceId);
    }

    private void Reload(string surfaceId)
    {
        if (!surfaces.TryGetValue(surfaceId, out var entry)) return; // a line not drawn yet reads the file when it is
        Load(entry);
        if (ShapeOf(entry) != entry.Shape) Fill(entry);
    }

    private void OnUiActionState(string changedBoardId, string itemId)
    {
        if (changedBoardId == boardId) Post(SyncSurfaceAgents);
    }

    /// The board changed: a moved line says so when its card is deleted, and offers it again when it comes back.
    private void OnBoardChanged()
    {
        if (disposed) return;
        if ((state.AiContextIds.Count > 0 ? state.AiContextIds.Count : state.SelectedItemIds.Count) == 1)
            context.Sync(); // the card may have been renamed without a change of selection
        foreach (var entry in surfaces.Values)
            if (entry.Kept is { Moved: true } && ShapeOf(entry) != entry.Shape) Fill(entry);
    }

    /// One surface the AI tab points to: the slot its line shows, the file as last read, its view while it lives in the
    /// chat, what the view was last shown from and what the slot holds.
    private sealed class ChatSurface(string surfaceId)
    {
        public string SurfaceId { get; } = surfaceId;

        public Border Slot { get; } = new();

        public BoardUiChatSurface? Kept { get; set; }

        public LiveCardView? View { get; set; }

        public string Key { get; set; } = "";

        public string Pictures { get; set; } = "";

        public string Shape { get; set; } = "";
    }
}
