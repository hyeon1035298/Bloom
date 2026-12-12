using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Mcp;

/// The live-card tools: board_ui (one surface's OpenUI Lang program, patch, state or delete, onto the board or into the
/// board AI's chat, or a read of it), board_ui_library (the library and its guide) and board_ui_events (what users
/// pressed on an external agent's cards). A board AI turn (ScopedBoardId) writes to its chat by default and may pick
/// the board; an agent from outside always places on the board. Deleting a card's surface counts as deleting that
/// card: the rolling delete window and its approval apply.
internal sealed partial class BoardMcpPolicy
{
    /// The longest header a live card takes, and the longest surface id.
    public const int MaxUiTitle = 300;

    /// What every key of board_ui's state starts with: it writes the program's `$name` state only.
    private const string StateKeyPrefix = "$";

    public async Task<BoardMcpUiResult> Ui(string? boardId, string? batchId, string? surfaceId, string? target, string? title, double? x, double? y, double? w,
        string? frameId, string? program, string? patch, JsonElement? state, bool delete, CancellationToken ct)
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
        string? surface = string.IsNullOrEmpty(surfaceId) ? null : surfaceId;
        if (surface is { Length: > MaxUiTitle }) throw new BoardMcpException("surfaceId is too long.");
        CheckPlace(x, y, w, null);
        string? frame = string.IsNullOrEmpty(frameId) ? null : Id(frameId, "frameId");
        if (program is not null && patch is not null) throw new BoardMcpException("Send program or patch, not both.");
        if (delete && (program is not null || patch is not null || state is not null)) throw new BoardMcpException("delete comes alone.");
        if ((patch is not null || delete) && surface is null) throw new BoardMcpException("patch and delete need the surfaceId of an existing surface.");
        JsonObject? values = state switch
        {
            null => null,
            { ValueKind: JsonValueKind.Object } o => JsonNode.Parse(o.GetRawText())!.AsObject(),
            _ => throw new BoardMcpException("state is an object of \"$name\": value."),
        };
        if (values is not null) CheckState(values);
        var call = new BoardMcpUiCall(where, boardAi)
        {
            SurfaceId = surface,
            Title = title,
            X = x,
            Y = y,
            W = w,
            FrameId = frame,
            Program = program,
            Patch = patch,
            State = values,
            Delete = delete,
        };
        if (call.IsRead && surface is null) throw new BoardMcpException("Give program to make a surface, or the surfaceId of one to read it.");

        var snapshot = await Existing(board, ct).ConfigureAwait(false);
        if (frame is not null && !snapshot.Frames.Any(f => f.Id == frame)) throw new BoardMcpException("No such frame: " + frame);
        DateTimeOffset now = utcNow();
        var deleted = delete ? snapshot.Items.Where(i => i.SurfaceId == surface).Select(i => i.Id).ToList() : [];
        bool approved = await ApproveCardDeletes(board, snapshot, deleted, now, ct).ConfigureAwait(false);

        var result = await backend.UiAsync(board, batch, call, ct).ConfigureAwait(false);
        OnUiCall?.Invoke(board, call, result);
        if (result.Errors.Count > 0 || !result.BoardChanged || result.Where != BoardMcpUiCall.TargetBoard) return result;
        if (!approved && result.Change == BoardMcpUiResult.ChangeDeleted) RecordDeletes(board, now, deleted.Count);
        const int count = 1; // one surface per call
        string summary = result.Change switch
        {
            BoardMcpUiResult.ChangeCreated => Tr($"AI가 라이브 카드 {count}개를 놓았습니다", $"AI placed {count} live cards"),
            BoardMcpUiResult.ChangeDeleted => Tr($"AI가 라이브 카드 {count}개를 삭제했습니다", $"AI deleted {count} live cards"),
            _ => Tr($"AI가 라이브 카드 {count}개를 수정했습니다", $"AI changed {count} live cards"),
        };
        Notify(board, batch, count, summary);
        return result;
    }

    /// board_ui_library: the same for every caller.
    public BoardMcpUiGuide UiLibrary() => backend.UiLibrary();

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

    /// An agent's state write holds `$name` keys only, stays within the stored state's limits (OpenUiLimits) and has no
    /// key a viewer's JavaScript would read through a prototype, at any depth: the rules a guest's ui.state write meets.
    private static void CheckState(JsonObject values)
    {
        foreach (var (key, _) in values)
        {
            if (!key.StartsWith(StateKeyPrefix, StringComparison.Ordinal) || key.Length == StateKeyPrefix.Length)
                throw new BoardMcpException($"state takes \"$name\" keys only, not \"{key}\".");
        }
        if (OpenUiJson.Utf8Size(values) > OpenUiLimits.MaxStateBytes) throw new BoardMcpException($"state is larger than {OpenUiLimits.MaxStateBytes} bytes.");
        // the object itself is the first level, as the session counts it
        if (OpenUiJson.Depth(values) > OpenUiLimits.MaxStateDepth + 1) throw new BoardMcpException($"state nests deeper than {OpenUiLimits.MaxStateDepth} levels.");
        if (HasPrototypeKey(values)) throw new BoardMcpException("state has a \"__proto__\", \"constructor\" or \"prototype\" key.");
    }

    private static bool HasPrototypeKey(JsonNode? node) => node switch
    {
        JsonObject o => o.Any(p => OpenUiValue.IsForbiddenKey(p.Key) || HasPrototypeKey(p.Value)),
        JsonArray a => a.Any(HasPrototypeKey),
        _ => false,
    };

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
