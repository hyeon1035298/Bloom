using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Board.OpenUi;

namespace Bloom.Board.App;

/// An agent's board_ui call applied to a board: one surface's program (whole or a patch) and state checked against
/// Bloom's library and written to its live card or, for the board's own AI, its chat surface (BoardUiChatStore). What
/// lands on the board is one MCP batch (BoardManager.ApplyAiBatch, so the notice's one click undoes it): a new surface
/// becomes a live card at BoardUiPlace's spot (the board AI's draft's spot when it drew one), an updated one gets its new
/// program, state, title or pictures, a deleted one goes like a card board_delete_items deletes. Pictures are fetched
/// first (BoardUiImages), outside the board's lock. A call whose program or state has errors changes nothing and returns
/// them; excess-args and warnings are applied and listed.
internal sealed class BoardUiSurfaces
{
    /// A new card's width when the call names none, and its height until the renderer measures its content.
    public const double DefaultWidth = 360;
    public const double DefaultHeight = 240;

    /// The longest header taken from a surface's own text when the call gives no title.
    private const int MaxTitleFromText = 80;

    /// A surface id the host makes: this, then part of a new id (letters and digits, so it also names a chat file).
    private const string NewSurfacePrefix = "card-";
    private const int NewSurfaceIdLength = 12;

    private const char HeadingMark = '#';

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

    /// Writes, reads or deletes the call's surface. Throws BoardMcpException for a surface that is not there (or a
    /// frame, or a chat id that cannot be one) and when the card changed between the check and the write.
    public async Task<BoardMcpUiResult> ApplyAsync(string boardId, string batchId, BoardMcpUiCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        var source = manager.Open(boardId);
        var doc = source.Snapshot();
        var found = call.SurfaceId is { } asked ? Find(boardId, doc, asked, call.BoardAi) : null;
        if (call.SurfaceId is not null && found is null && call.Program is null) throw new BoardMcpException("No such surface: " + call.SurfaceId);
        if (found is not null && call.IsRead) return ReadResult(batchId, found);
        if (found is not null && call.Delete) return Delete(boardId, batchId, found);

        string id = call.SurfaceId ?? NewSurfacePrefix + BoardOpFactory.NewId()[..NewSurfaceIdLength];
        string where = found?.Where ?? call.Target;
        if (found is null && where == BoardMcpUiCall.TargetChat && !BoardUiChatStore.IsSurfaceId(id))
            throw new BoardMcpException($"A surface in the chat needs a surfaceId of letters, digits, - and _ ({BoardUiChatStore.MaxSurfaceIdLength} at most).");

        var written = Write(found?.Program, found?.State, call);
        var empty = new BoardMcpUiResult(batchId, id, where, BoardMcpUiResult.ChangeNone)
        {
            ItemId = found?.Card?.Id,
            Warnings = written.Warnings,
            Unresolved = written.Session.Unresolved,
            Orphans = written.Session.Orphans,
        };
        if (written.Errors.Count > 0) return empty with { Errors = written.Errors };

        var images = new BoardUiImages(source.Dir, async (url, token) =>
        {
            manager.CheckCurrent(source);
            var result = await download(url, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            manager.CheckCurrent(source);
            return result;
        });
        var table = await images.TableAsync(id, written.Session, found?.Images, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        manager.CheckCurrent(source);
        string title = call.Title ?? found?.Title ?? TitleOf(written.Session) ?? id;

        if (where == BoardMcpUiCall.TargetChat)
        {
            bool created = found is null;
            var updated = new BoardUiChatSurface
            {
                SurfaceId = id,
                Library = BloomBoardLibrary.Id,
                Title = title,
                Program = written.Program,
                State = Element(written.State),
                Images = table,
                CreatedAt = found?.Chat?.CreatedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            if (!manager.UiChat.TrySave(source, updated, found?.Chat))
                throw new BoardMcpException($"The surface {id} changed meanwhile: read it and send again.");
            if (created) manager.Ai.AppendSurfaceLine(boardId, id, title);
            return empty with { Change = created ? BoardMcpUiResult.ChangeCreated : BoardMcpUiResult.ChangeUpdated, ImageErrors = images.Errors };
        }

        var draft = found is null ? DraftSpot(boardId, call) : null; // asked before the board's lock: the drafts have their own
        string? itemId = found?.Card?.Id;
        var applied = manager.ApplyAiBatch(boardId, batchId, session =>
        {
            var now = session.Snapshot();
            var card = LiveCard(now, id);
            if (found?.Card is null)
            {
                if (card is not null) throw new BoardMcpException($"A surface {id} was placed meanwhile: read it and send again.");
                var spot = Spot(now, call, draft) ?? throw new BoardMcpException("No such frame: " + call.FrameId);
                var ui = new BoardUi
                {
                    SurfaceId = id,
                    Library = BloomBoardLibrary.Id,
                    Title = title,
                    Program = written.Program,
                    State = Element(written.State),
                    Agent = call.BoardAi ? BoardUi.AgentBoard : BoardUi.AgentExternal,
                    Images = table,
                };
                var item = BoardUiOps.NewCard(ui, spot.X, spot.Y, spot.W, DefaultHeight);
                item.Z = new BoardPlacement(now).NextZ();
                item.FrameId = spot.FrameId;
                itemId = item.Id;
                return [BoardUiOps.Create(session.Ops, item, batchId)];
            }
            if (card?.Ui is not { } before || card.Id != found.Card.Id) throw new BoardMcpException($"The surface {id} was deleted meanwhile.");
            if (before.Program != found.Program || (call.Title is not null && before.Title != found.Title)
                || (call.State is not null && call.State.Any(pair => Changed(found.State, before.State, pair.Key))))
                throw new BoardMcpException($"The surface {id} changed meanwhile: read it and send again.");
            // the user may have filled something in since the check: the state is laid over what is stored now
            var state = call.State is null ? null : Write(before.Program, before.State, call);
            if (state is { Errors.Count: > 0 }) throw new BoardMcpException(string.Join(" ", state.Errors.Select(e => e["message"]?.GetValue<string>())));
            var ops = new List<BoardOp>();
            if (written.Program != before.Program) ops.Add(BoardUiOps.SetProgram(session.Ops, card.Id, written.Program, batchId));
            if (state is not null && !JsonNode.DeepEquals(state.State, JsonNode.Parse(before.State.GetRawText())))
                ops.Add(BoardUiOps.SetState(session.Ops, card.Id, Element(state.State), batchId));
            if (call.Title is not null && title != before.Title) ops.Add(BoardUiOps.SetTitle(session.Ops, card.Id, title, batchId));
            if (!SameTable(before.Images, table)) ops.Add(BoardUiOps.SetImages(session.Ops, card.Id, table, batchId));
            return ops;
        }, source);
        string change = found is null ? BoardMcpUiResult.ChangeCreated : applied.Count > 0 ? BoardMcpUiResult.ChangeUpdated : BoardMcpUiResult.ChangeNone;
        return empty with { Change = change, ItemId = itemId, ImageErrors = images.Errors, BoardChanged = applied.Count > 0 };
    }

    /// The spot the board AI's draft of `call` stands on in the board's running turn, so the card lands there; null when
    /// no draft matches (BoardUiPlace places it).
    internal BoardUiSpot? DraftSpot(string boardId, BoardMcpUiCall call) => manager.Ai.DraftOf(boardId)?.DraftPlaceFor(call);

    /// Where a new card goes: the call's own place first, the draft's spot for what the call leaves out (not counted
    /// again, so the card lands where its draft stood), else BoardUiPlace's rule. A draft that read another width or frame
    /// than the call has gives way to the call. Null when the frame is not there.
    private static BoardUiSpot? Spot(BoardDoc doc, BoardMcpUiCall call, BoardUiSpot? draft)
    {
        bool draftHolds = draft is not null
            && (call.W is null || call.W == draft.W)
            && (call.FrameId is null || call.FrameId == draft.FrameId)
            && (draft.FrameId is null || doc.Frames.Exists(f => f.Id == draft.FrameId));
        return draftHolds ? draft! with { X = call.X ?? draft.X, Y = call.Y ?? draft.Y } : BoardUiPlace.Resolve(doc, call.X, call.Y, call.W, call.FrameId, []);
    }

    /// The surface `surfaceId` as it stands: its card, else (for the board AI) its chat surface not yet moved; null when
    /// it has neither.
    private Found? Find(string boardId, BoardDoc doc, string surfaceId, bool boardAi)
    {
        if (LiveCard(doc, surfaceId) is { Ui: { } ui } card) return new Found(BoardMcpUiCall.TargetBoard, card, null, ui.Program, ui.State, ui.Title, ui.Images);
        if (boardAi && manager.UiChat.Find(boardId, surfaceId) is { Moved: false } chat)
            return new Found(BoardMcpUiCall.TargetChat, null, chat, chat.Program ?? "", chat.State ?? BoardJson.EmptyObject, chat.Title, chat.Images);
        return null;
    }

    /// The call's program (whole, merged from a patch, or the stored one) rendered with the stored state and the call's
    /// state over it, and what of that refuses the call.
    private static Written Write(string? storedProgram, JsonElement? storedState, BoardMcpUiCall call)
    {
        string program = call.Program ?? (call.Patch is { } patch ? OpenUiMerge.Merge(storedProgram ?? "", patch) : storedProgram ?? "");
        var state = storedState is { ValueKind: JsonValueKind.Object } s ? JsonNode.Parse(s.GetRawText())!.AsObject() : new JsonObject();
        if (call.State is { } values)
        {
            foreach (var (key, value) in values)
            {
                if (value is null) state.Remove(key);
                else state[key] = value.DeepClone();
            }
        }
        // A bound value must not be interpolated into a title or a picture URL before the board checks the write.
        if (state.Count > 0 && program.Contains("Input", StringComparison.Ordinal)
            && BoardPasswords.TryStrip(program, Element(state), out var safe))
            state = JsonNode.Parse(safe.GetRawText())!.AsObject();
        var session = BoardUiPrograms.Open(program, state);
        // a value the call set back to its default is not stored: the card follows the default from then on
        if (call.State is not null) state = session.PersistableState();
        var errors = new List<JsonObject>();
        var warnings = new List<JsonObject>();
        foreach (var error in session.Errors)
            (error.IsWarning || error.Code == OpenUiErrorCodes.ExcessArgs ? warnings : errors).Add(error.ToJson());
        errors.AddRange(BoardUiLimits.Check(session).Select(e => e.ToJson()));
        return new Written(program, state, session, errors, warnings);
    }

    /// A read: the surface's program and its state with the defaults under it.
    private static BoardMcpUiResult ReadResult(string batchId, Found found)
    {
        var session = BoardUiPrograms.Open(found.Program, found.State);
        return new BoardMcpUiResult(batchId, found.SurfaceId, found.Where, BoardMcpUiResult.ChangeNone)
        {
            ItemId = found.Card?.Id,
            Program = found.Program,
            State = BoardUiPrograms.StateOf(session),
            Warnings = session.Errors.Select(e => e.ToJson()).ToList(),
            Unresolved = session.Unresolved,
            Orphans = session.Orphans,
        };
    }

    /// A delete: the card as one op of the batch, or the chat surface's file (not on the board's undo stack).
    private BoardMcpUiResult Delete(string boardId, string batchId, Found found)
    {
        var result = new BoardMcpUiResult(batchId, found.SurfaceId, found.Where, BoardMcpUiResult.ChangeDeleted) { ItemId = found.Card?.Id };
        if (found.Card is not { } card) return manager.UiChat.Remove(boardId, found.SurfaceId) ? result : result with { Change = BoardMcpUiResult.ChangeNone };
        var applied = manager.ApplyAiBatch(boardId, batchId, session =>
            session.Snapshot().Items.Exists(i => i.Id == card.Id && i.DeletedAt is null) ? [session.Ops.Delete(BoardEntityKind.Item, card.Id, batchId)] : []);
        return applied.Count > 0 ? result with { BoardChanged = true } : result with { Change = BoardMcpUiResult.ChangeNone };
    }

    /// The header when the call gives none: the first text the card shows (a heading's marks left out); null when it
    /// shows none.
    private static string? TitleOf(OpenUiSession session)
    {
        if (session.Root is not { } root) return null;
        var pending = new Stack<OpenUiNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Type == "TextContent" && node.Prop("text").AsString() is { } text)
            {
                string line = text.Trim().ReplaceLineEndings(" ").TrimStart(HeadingMark).Trim();
                if (line.Length > 0) return BoardAiCoordinator.Clip(line, MaxTitleFromText);
            }
            foreach (var child in node.Children().Reverse()) pending.Push(child);
        }
        return null;
    }

    private static bool Changed(JsonElement earlier, JsonElement now, string key)
    {
        if (earlier.ValueKind != JsonValueKind.Object || now.ValueKind != JsonValueKind.Object) return !JsonElement.DeepEquals(earlier, now);
        bool had = earlier.TryGetProperty(key, out var a), has = now.TryGetProperty(key, out var b);
        return had != has || (had && !JsonElement.DeepEquals(a, b));
    }

    private static bool SameTable(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v == p.Value);

    private static JsonElement Element(JsonObject node) => BoardJson.Parse(node.ToJsonString());

    /// A surface as the call found it: where it lives (its card, or its chat file), and its program, state, title and
    /// pictures.
    private sealed record Found(string Where, BoardItem? Card, BoardUiChatSurface? Chat, string Program, JsonElement State, string Title, IReadOnlyDictionary<string, string> Images)
    {
        public string SurfaceId => Card?.Ui?.SurfaceId ?? Chat!.SurfaceId;
    }

    /// The program and state a call would store, the session that rendered them, and what refuses or warns.
    private sealed record Written(string Program, JsonObject State, OpenUiSession Session, List<JsonObject> Errors, List<JsonObject> Warnings);
}
