using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// board_ui, board_ui_catalog and board_ui_events: the live cards (BoardUiSurfaces), the catalogs they are drawn from
/// (BoardUiCatalogs) and their external agents' queue (BoardUiEvents).
internal sealed partial class BoardMcpBackend
{
    public async Task<BoardMcpUiResult> UiAsync(string boardId, string batchId, BoardMcpUiCall call, CancellationToken ct)
    {
        if (!Listed(boardId)) throw new BoardMcpException("No such board: " + boardId);
        try
        {
            return await manager.UiSurfaces.ApplyAsync(boardId, batchId, call, ct).ConfigureAwait(false);
        }
        catch (KeyNotFoundException)
        {
            throw new BoardMcpException("No such board: " + boardId);
        }
    }

    public Task<BoardMcpUiEvents> UiEventsAsync(string boardId, string? surfaceId, TimeSpan wait, CancellationToken ct) =>
        manager.UiEvents.TakeAsync(boardId, surfaceId, wait, ct);

    public JsonElement UiCatalog() => manager.UiCatalogs.Answer();
}
