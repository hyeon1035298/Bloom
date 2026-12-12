using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// board_ui, board_ui_library and board_ui_events: the live cards (BoardUiSurfaces), the library they are written
/// against (BoardUiPrograms) and their external agents' queue (BoardUiEvents).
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

    public BoardMcpUiGuide UiLibrary() => manager.UiPrograms.Answer();
}
