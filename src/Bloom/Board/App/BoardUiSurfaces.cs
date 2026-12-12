using System;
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
/// first (BoardUiImages), outside the board's lock.
internal sealed class BoardUiSurfaces
{
    /// A new card's width when the call names none, and its height until the renderer measures its content.
    public const double DefaultWidth = 360;
    public const double DefaultHeight = 240;

    private const string NotReadyCode = "not-available";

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

    /// Writes, reads or deletes the call's surface. Refuses every call until the program write is in place.
    public Task<BoardMcpUiResult> ApplyAsync(string boardId, string batchId, BoardMcpUiCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        ct.ThrowIfCancellationRequested();
        var error = new OpenUiError(OpenUiErrorCodes.SourceParser, NotReadyCode, "Live cards cannot be written on this board yet.");
        return Task.FromResult(new BoardMcpUiResult(batchId, call.SurfaceId ?? "", call.Target, BoardMcpUiResult.ChangeNone)
        {
            Errors = [error.ToJson()],
        });
    }

    /// The spot the board AI's draft of `call` stands on in the board's running turn, so the card lands there; null when
    /// no draft matches (BoardUiPlace places it).
    internal BoardUiSpot? DraftSpot(string boardId, BoardMcpUiCall call) => manager.Ai.DraftOf(boardId)?.DraftPlaceFor(call);
}
