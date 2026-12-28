using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Lab;

namespace Bloom.Board.App;

/// Where a change to an open board came from: the user here (Local, Undo, Redo), a guest of the share (Remote), or the
/// board's AI (Ai: an MCP batch, its undo, the AI task card's own bookkeeping).
internal enum BoardChangeSource
{
    Local,
    Undo,
    Redo,
    Remote,
    Ai,
}

/// An open board changed. Ops are the ones that were new (already applied and logged); Origin is the guest's client id
/// for Remote, the MCP batch id for Ai, null otherwise.
internal sealed record BoardChanged(string BoardId, BoardChangeSource Source, IReadOnlyList<BoardOp> Ops, string? Origin);

/// A team chat message kept in the board's chat.jsonl: typed here (FromPeer false) or sent by a guest of the share.
internal sealed record BoardChatAppended(string BoardId, BoardChatMessage Message, bool FromPeer);

/// A live surface in the board AI's chat was made, changed, filled in, removed or moved to the board
/// (BoardUiChatStore.Find has it as it is now; null when removed).
internal sealed record BoardUiChatChanged(string BoardId, string SurfaceId);

/// How far a share is.
internal enum BoardShareState
{
    Starting,
    Live,
    Stopping,
    Stopped,
    Failed,
}

/// A share's state for the share popover. PublicOrigin is the tunnel's or tailnet's address (no token, no key); Error is
/// a line for the user when it failed.
internal sealed record BoardShareStatus(string BoardId, BoardShareState State, string? PublicOrigin, string? Error)
{
    public bool RouteRemovalUnconfirmed { get; init; }
}

/// Everyone in a share's waiting room or admitted, in the order they arrived.
internal sealed record BoardSharePeers(string BoardId, IReadOnlyList<WaitingClient> Peers);

/// A markdown card's soft lock as a guest of the share holds it (relayed, never written to the board).
internal sealed record BoardLeaseChanged(string BoardId, string ItemId, EditingLease Lease);

/// A guest's pointer on a shared board (board coordinates; relayed, never written to the board). Laser: the number of
/// the guest's laser press while it is down, else null.
internal sealed record BoardCursorMoved(string BoardId, string PeerId, string Nick, double X, double Y, int? Laser);

/// What `board_export_frame` asks the renderer for: the frame (null: the whole board) of the board as it stands, written
/// as a PNG to OutputPath. The agent is told only the returned file's name, never its folder.
internal sealed record BoardFrameExport(string BoardId, string? FrameId, BoardDoc Doc, string BoardDir, string OutputPath);

/// Renders a frame to a PNG (the WPF board view plugs one in; headless runs have none and the tool says so).
internal delegate Task<string> BoardFrameExporter(BoardFrameExport request, CancellationToken ct);

/// Downloads a reference image an agent named by URL: its bytes and its sniffed extension (".png").
internal delegate Task<(byte[] Bytes, string Extension)> BoardImageDownloader(string url, CancellationToken ct);

/// What a BoardManager is made with. Everything has a working default; tests and the WPF host replace the seams.
internal sealed record BoardManagerOptions
{
    /// The board MCP's pipe; null: Paths.Pipe(BoardMcpHost.PipeSuffix), the installed or dev Bloom's own.
    public string? McpPipeName { get; init; }

    /// What an AI chat starts as the board MCP relay (`<command> --board-mcp <pipe>`); null: this Bloom.exe.
    public string? BoardMcpCommand { get; init; }

    /// board_export_frame's renderer; null: the tool answers that export is not available.
    public BoardFrameExporter? FrameExporter { get; init; }

    /// board_add_items' imageUrl download; null: BoardWebImageFetcher.DownloadAsync (HTTPS, public IPs, 20 MB).
    public BoardImageDownloader? ImageDownloader { get; init; }

    /// Runs one board AI turn; null: ClaudeBoardRunner (`claude -p` with the board MCP only).
    public IBoardAiRunner? AiRunner { get; init; }

    /// The MCP policy's clock (its 10-minute delete window); null: the system clock.
    public Func<DateTimeOffset>? UtcNow { get; init; }

    /// Where the share's lines go (a share link is always masked first); null: Bloom's log.
    public Action<string>? Log { get; init; }

    /// A new 디자인 실험실 session of the kind with the files as its inputs, started at once when the kind starts without
    /// questions → the session; null: the lab is off or the session couldn't be made. Null: no lab (headless runs).
    public Func<LabKind, IReadOnlyList<string>, LabSession?>? StartLab { get; init; }

    /// Shows a lab session's screen, by its id.
    public Action<string>? OpenLab { get; init; }

    /// Stops a lab session's run, by its id.
    public Action<string>? StopLab { get; init; }
}
