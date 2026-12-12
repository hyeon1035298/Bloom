using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Mcp;

/// The live-card tools: board_ui (A2UI messages onto the board, or into the board AI's chat), board_ui_catalog (what
/// may be drawn) and board_ui_events (what users pressed on an external agent's cards). A board AI turn (ScopedBoardId)
/// writes to its chat by default and may pick the board; an agent from outside always places on the board. A
/// deleteSurface of a card counts as deleting that card: the rolling delete window and its approval apply.
internal sealed partial class BoardMcpPolicy
{
    /// The longest header a live card takes.
    public const int MaxUiTitle = 300;

    public async Task<BoardMcpUiResult> Ui(string? boardId, string? batchId, string? target, string? title, double? x, double? y, double? w,
        string? frameId, JsonElement? messages, CancellationToken ct)
    {
        string board = Board(boardId), batch = Batch(batchId);
        bool boardAi = ScopedBoardId is not null;
        string where = target switch
        {
            null or "" => boardAi ? BoardMcpUiCall.TargetChat : BoardMcpUiCall.TargetBoard,
            BoardMcpUiCall.TargetBoard or BoardMcpUiCall.TargetChat => target,
            _ => throw new BoardMcpException("target is \"board\" or \"chat\"."),
        };
        if (where == BoardMcpUiCall.TargetChat && !boardAi)
            throw new BoardMcpException("target \"chat\" is the board AI's own chat; an agent connected from outside places live cards on the board.");
        if (title is { Length: > MaxUiTitle }) throw new BoardMcpException($"title is longer than {MaxUiTitle} characters.");
        CheckPlace(x, y, w, null);
        string? frame = string.IsNullOrEmpty(frameId) ? null : Id(frameId, "frameId");
        if (messages is not { ValueKind: JsonValueKind.Array } list) throw new BoardMcpException("messages must be a list of A2UI messages.");
        int count = list.GetArrayLength();
        if (count == 0) throw new BoardMcpException("messages is empty.");
        if (count > MaxUiMessages) throw new BoardMcpException($"Too many messages in one call (limit {MaxUiMessages}).");
        var node = JsonNode.Parse(list.GetRawText())!;

        var snapshot = await Existing(board, ct).ConfigureAwait(false);
        if (frame is not null && !snapshot.Frames.Any(f => f.Id == frame)) throw new BoardMcpException("No such frame: " + frame);
        DateTimeOffset now = utcNow();
        bool approved = await ApproveCardDeletes(board, snapshot, DeletedCards(node, snapshot), now, ct).ConfigureAwait(false);

        var call = new BoardMcpUiCall(node, where, boardAi) { Title = title, X = x, Y = y, W = w, FrameId = frame };
        var result = await backend.UiAsync(board, batch, call, ct).ConfigureAwait(false);
        var onBoard = result.Surfaces.Where(s => s.Where == BoardMcpUiCall.TargetBoard).ToList();
        if (result.Errors.Count > 0 || !result.BoardChanged || onBoard.Count == 0) return result;
        int created = onBoard.Count(s => s.Change == BoardMcpUiSurface.Created);
        int deleted = onBoard.Count(s => s.Change == BoardMcpUiSurface.Deleted);
        if (!approved && deleted > 0) RecordDeletes(board, now, deleted);
        string summary = created > 0 ? Tr($"AI가 라이브 카드 {created}개를 놓았습니다", $"AI placed {created} live cards")
            : deleted == onBoard.Count ? Tr($"AI가 라이브 카드 {deleted}개를 삭제했습니다", $"AI deleted {deleted} live cards")
            : Tr($"AI가 라이브 카드 {onBoard.Count}개를 수정했습니다", $"AI changed {onBoard.Count} live cards");
        Notify(board, batch, onBoard.Count, summary);
        return result;
    }

    /// board_ui_catalog: the same for every caller, read fresh from the build.
    public static JsonObject UiCatalog() => BoardMcpUiCatalog.Build();

    public async Task<BoardMcpUiEvents> UiEvents(string? boardId, string? surfaceId, double? waitSeconds, CancellationToken ct)
    {
        string board = Board(boardId);
        double wait = waitSeconds ?? DefaultUiWaitSeconds;
        if (!double.IsFinite(wait) || wait < 0) throw new BoardMcpException($"waitSeconds is a number from 0 to {MaxUiWaitSeconds}.");
        wait = Math.Min(wait, MaxUiWaitSeconds);
        if (surfaceId is { Length: > MaxUiTitle }) throw new BoardMcpException("surfaceId is too long.");
        await Existing(board, ct).ConfigureAwait(false);
        return await backend.UiEventsAsync(board, string.IsNullOrEmpty(surfaceId) ? null : surfaceId, TimeSpan.FromSeconds(wait), ct).ConfigureAwait(false);
    }

    /// The ids of the live cards on the board that the call's deleteSurface messages name.
    private static List<string> DeletedCards(JsonNode messages, BoardMcpSnapshot snapshot)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var message in messages.AsArray())
        {
            if (message is JsonObject m && m["deleteSurface"] is JsonObject body && body["surfaceId"] is JsonValue id && id.TryGetValue(out string? surface))
                named.Add(surface);
        }
        return snapshot.Items.Where(i => i.SurfaceId is { } s && named.Contains(s)).Select(i => i.Id).ToList();
    }

    /// board_delete_items' rule for these cards: true when it needed and got the user's yes (the window starts over),
    /// false when it did not need it; throws when the user said no or cannot be asked.
    private async Task<bool> ApproveCardDeletes(string board, BoardMcpSnapshot snapshot, List<string> ids, DateTimeOffset now, CancellationToken ct)
    {
        int count = ids.Count;
        if (count == 0) return false;
        int recent = RecentDeleteCount(board, now);
        if (!IsDestructiveDelete(count, false, false) && recent + count < BulkDelete) return false;
        if (ApproveDestructive is not { } approve)
            throw new BoardMcpException("Not deleted: this needs the user's approval, and Bloom cannot ask for it right now.");
        if (!await approve(new BoardDeleteAsk(board, ids, false, ItemsReason(snapshot, count, recent + count)), ct).ConfigureAwait(false))
            throw new BoardMcpException("Not deleted: the user did not allow it.");
        ct.ThrowIfCancellationRequested();
        ResetDeleteWindow(board);
        return true;
    }
}
