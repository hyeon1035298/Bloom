using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.A2ui;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// An agent's board_ui call applied to a board: its A2UI messages run against the board's live cards (found by surface
/// id) and, for the board's own AI, its chat surfaces (BoardUiChatStore), all or nothing (A2uiBatch). What lands on the
/// board is one MCP batch (BoardManager.ApplyAiBatch, so the notice's one click undoes it): a created surface becomes a
/// live card where the call put it or at the board's next free place (inside its frame when it named one), an updated
/// one gets new components, data, title or pictures, a deleted one goes like a card board_delete_items deletes. Surfaces
/// created with target chat go into the AI's chat instead. Pictures are fetched first (BoardUiImages), outside the
/// board's lock, and the messages are applied again inside it, against the board as it then stands.
internal sealed class BoardUiSurfaces
{
    /// A new card's width when the call names none, and its height until the renderer measures its content.
    public const double DefaultWidth = 360;
    public const double DefaultHeight = 240;

    /// The longest header taken from a surface's own text when the call gives no title.
    private const int MaxTitleFromText = 80;

    private readonly BoardManager manager;
    private readonly BoardImageDownloader download;

    public BoardUiSurfaces(BoardManager manager, BoardImageDownloader download)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(download);
        this.manager = manager;
        this.download = download;
    }

    /// The live card of `surfaceId` on the board; null when none is.
    public static BoardItem? LiveCard(BoardDoc doc, string surfaceId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return doc.Items.Find(i => i.DeletedAt is null && i.Kind == BoardItemKind.Ui && i.Ui?.SurfaceId == surfaceId);
    }

    /// A card's surface as the A2UI core keeps it.
    public static A2uiSurfaceState StateOf(BoardUi ui, A2uiCatalogSet catalogs)
    {
        ArgumentNullException.ThrowIfNull(ui);
        return A2uiSurfaceState.Load(ui.SurfaceId, ui.CatalogId.Length > 0 ? ui.CatalogId : null, ui.SendDataModel, Node(ui.Components), Node(ui.Data), catalogs);
    }

    public async Task<BoardMcpUiResult> ApplyAsync(string boardId, string batchId, BoardMcpUiCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        var doc = manager.Snapshot(boardId); // opens the board first, so the catalogs below are kept while it is open
        var catalogs = manager.UiCatalogs.Set();
        var checkedFirst = A2uiBatch.Apply(call.Messages, id => Lookup(boardId, doc, id, call.BoardAi, catalogs), catalogs);
        if (!checkedFirst.Ok) return Failed(batchId, checkedFirst.ErrorMessages);
        if (call.Target == BoardMcpUiCall.TargetChat && BadChatId(call.Messages, checkedFirst, doc) is { } bad) return Failed(batchId, [bad.ToMessage()]);

        var images = new BoardUiImages(manager.BoardDir(boardId), download);
        var tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var change in checkedFirst.Changes)
        {
            if (change.State is { } state) tables[change.SurfaceId] = await images.TableAsync(state, ImagesBefore(boardId, doc, change.SurfaceId, call.BoardAi), catalogs, ct).ConfigureAwait(false);
        }
        ct.ThrowIfCancellationRequested();

        var surfaces = new List<BoardMcpUiSurface>();
        var toChat = new List<A2uiSurfaceChange>();
        A2uiBatchResult result = checkedFirst;
        var applied = manager.ApplyAiBatch(boardId, batchId, session =>
        {
            surfaces.Clear();
            toChat.Clear();
            var now = session.Snapshot();
            result = A2uiBatch.Apply(call.Messages, id => Lookup(boardId, now, id, call.BoardAi, catalogs), catalogs);
            return result.Ok ? BoardOps(session, now, batchId, call, result, tables, surfaces, toChat) : [];
        });
        if (!result.Ok) return Failed(batchId, result.ErrorMessages);
        foreach (var change in toChat) surfaces.Add(ToChat(boardId, change, call, tables));
        return new BoardMcpUiResult(batchId, surfaces, [])
        {
            Replies = result.Replies,
            ImageErrors = images.Errors,
            BoardChanged = applied.Count > 0,
        };
    }

    private static BoardMcpUiResult Failed(string batchId, IEnumerable<JsonObject> errors) => new(batchId, [], errors.ToList());

    /// A surface as it stands: its card, else (for the board AI) its chat surface; null when it has none.
    private A2uiSurfaceState? Lookup(string boardId, BoardDoc doc, string surfaceId, bool boardAi, A2uiCatalogSet catalogs)
    {
        if (LiveCard(doc, surfaceId) is { Ui: { } ui }) return StateOf(ui, catalogs);
        return boardAi ? manager.UiChat.Find(boardId, surfaceId)?.State(catalogs) : null;
    }

    private IReadOnlyDictionary<string, string>? ImagesBefore(string boardId, BoardDoc doc, string surfaceId, bool boardAi) =>
        LiveCard(doc, surfaceId) is { Ui: { } ui } ? ui.Images
        : boardAi ? manager.UiChat.Find(boardId, surfaceId)?.Images
        : null;

    /// A chat surface's id becomes a file name: the first one created in the chat that is not one is refused, pointing at
    /// its createSurface.
    private static A2uiError? BadChatId(JsonNode messages, A2uiBatchResult result, BoardDoc doc)
    {
        var created = result.Changes.Where(c => c.Kind == A2uiChangeKind.Created && LiveCard(doc, c.SurfaceId) is null).Select(c => c.SurfaceId).ToHashSet(StringComparer.Ordinal);
        var list = messages as JsonArray ?? [];
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i]?["createSurface"]?["surfaceId"] is JsonValue value && value.TryGetValue(out string? id) && created.Contains(id) && !BoardUiChatStore.IsSurfaceId(id))
            {
                return new A2uiError(A2uiErrorKind.Validation,
                    $"A surface in the chat needs a surfaceId of letters, digits, - and _ ({BoardUiChatStore.MaxSurfaceIdLength} at most).", id, $"/{i}/createSurface/surfaceId");
            }
        }
        return null;
    }

    /// The ops of the batch's board side; the changes that belong to the chat go to `toChat`.
    private static List<BoardOp> BoardOps(BoardSession session, BoardDoc doc, string batchId, BoardMcpUiCall call, A2uiBatchResult result,
        Dictionary<string, Dictionary<string, string>> tables, List<BoardMcpUiSurface> surfaces, List<A2uiSurfaceChange> toChat)
    {
        var ops = new List<BoardOp>();
        var place = new BoardPlacement(doc);
        BoardFrame? frame = call.FrameId is { } frameId ? doc.Frames.Find(f => f.Id == frameId) ?? throw new BoardMcpException("No such frame: " + frameId) : null;
        int placed = 0;
        foreach (var change in result.Changes)
        {
            var card = LiveCard(doc, change.SurfaceId);
            if (card is null && !(change.Kind == A2uiChangeKind.Created && call.Target == BoardMcpUiCall.TargetBoard))
            {
                toChat.Add(change);
                continue;
            }
            string id = change.SurfaceId;
            switch (change.Kind)
            {
                case A2uiChangeKind.Created:
                    var state = change.State!;
                    double w = call.W ?? DefaultWidth;
                    var (x, y) = place.Next(w, DefaultHeight, frame);
                    var ui = new BoardUi
                    {
                        SurfaceId = id,
                        CatalogId = state.CatalogId ?? "",
                        Title = call.Title ?? TitleOf(state),
                        Components = Element(state.ComponentsJson()),
                        Data = Element(state.DataJson()),
                        SendDataModel = state.SendDataModel,
                        Agent = call.BoardAi ? BoardUi.AgentBoard : BoardUi.AgentExternal,
                        Images = tables.GetValueOrDefault(id) ?? [],
                    };
                    // a place the call gave is the first card's; the others follow it to the right
                    var item = BoardUiOps.NewCard(ui, call.X is { } gx ? gx + (placed * (w + BoardPlacement.Gap)) : x, call.Y ?? y, w, DefaultHeight);
                    item.Z = place.NextZ();
                    item.FrameId = frame?.Id;
                    placed++;
                    ops.Add(BoardUiOps.Create(session.Ops, item, batchId));
                    surfaces.Add(new BoardMcpUiSurface(id, item.Id, BoardMcpUiCall.TargetBoard, BoardMcpUiSurface.Created));
                    break;
                case A2uiChangeKind.Updated:
                    var before = card!.Ui!;
                    var after = change.State!;
                    var components = after.ComponentsJson();
                    if (!A2uiJson.DeepEquals(Node(before.Components), components)) ops.Add(BoardUiOps.SetComponents(session.Ops, card.Id, Element(components), batchId));
                    var data = after.DataJson();
                    if (!A2uiJson.DeepEquals(Node(before.Data), data)) ops.Add(BoardUiOps.SetData(session.Ops, card.Id, Element(data), batchId));
                    if (call.Title is { } title && title != before.Title) ops.Add(BoardUiOps.SetTitle(session.Ops, card.Id, title, batchId));
                    var table = tables.GetValueOrDefault(id) ?? [];
                    if (!SameTable(before.Images, table)) ops.Add(BoardUiOps.SetImages(session.Ops, card.Id, table, batchId));
                    surfaces.Add(new BoardMcpUiSurface(id, card.Id, BoardMcpUiCall.TargetBoard, BoardMcpUiSurface.Updated));
                    break;
                case A2uiChangeKind.Deleted:
                    ops.Add(session.Ops.Delete(BoardEntityKind.Item, card!.Id, batchId));
                    surfaces.Add(new BoardMcpUiSurface(id, card.Id, BoardMcpUiCall.TargetBoard, BoardMcpUiSurface.Deleted));
                    break;
            }
        }
        return ops;
    }

    /// A change to a surface in the board AI's chat: its file written or removed (not on the board's undo stack), and a
    /// new one announced in the AI stream.
    private BoardMcpUiSurface ToChat(string boardId, A2uiSurfaceChange change, BoardMcpUiCall call, Dictionary<string, Dictionary<string, string>> tables)
    {
        string id = change.SurfaceId;
        if (change.Kind == A2uiChangeKind.Deleted)
        {
            manager.UiChat.Remove(boardId, id);
            return new BoardMcpUiSurface(id, null, BoardMcpUiCall.TargetChat, BoardMcpUiSurface.Deleted);
        }
        var state = change.State!;
        var kept = change.Kind == A2uiChangeKind.Updated ? manager.UiChat.Find(boardId, id) : null;
        var surface = new BoardUiChatSurface
        {
            SurfaceId = id,
            CatalogId = state.CatalogId,
            Title = call.Title ?? kept?.Title ?? TitleOf(state),
            SendDataModel = state.SendDataModel,
            Components = Element(state.ComponentsJson()),
            Data = Element(state.DataJson()),
            Images = tables.GetValueOrDefault(id) ?? [],
            CreatedAt = kept?.CreatedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        manager.UiChat.Save(boardId, surface);
        if (change.Kind == A2uiChangeKind.Created) manager.Ai.AppendSurfaceLine(boardId, id, surface.Title);
        return new BoardMcpUiSurface(id, null, BoardMcpUiCall.TargetChat, change.Kind == A2uiChangeKind.Created ? BoardMcpUiSurface.Created : BoardMcpUiSurface.Updated);
    }

    /// The header when the call gives none: the surface's first plain Text, else its id.
    private static string TitleOf(A2uiSurfaceState state)
    {
        foreach (var component in state.ComponentsJson().OfType<JsonObject>())
        {
            if (A2uiJson.AsString(component["component"]) == "Text" && A2uiJson.AsString(component["text"]) is { } text && text.Trim().Length > 0)
                return BoardAiCoordinator.Clip(text.Trim().ReplaceLineEndings(" "), MaxTitleFromText);
        }
        return state.SurfaceId;
    }

    private static bool SameTable(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);

    private static JsonElement Element(JsonNode node) => BoardJson.Parse(node.ToJsonString());

    private static JsonNode? Node(JsonElement value) => value.ValueKind is JsonValueKind.Undefined ? null : JsonNode.Parse(value.GetRawText());
}
