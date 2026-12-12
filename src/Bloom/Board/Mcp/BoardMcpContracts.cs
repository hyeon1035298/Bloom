using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Mcp;

/// Everything the board MCP can reach (ADR 0003): boards, and nothing else of the PC. BoardMcpPolicy checks each call
/// before it gets here. An implementation throws BoardMcpException for what the agent should be told (no such item);
/// calls may come from several connections at once.
internal interface IBoardMcpBackend
{
    /// board_list: the open and recent boards.
    Task<IReadOnlyList<BoardMcpSummary>> ListAsync(CancellationToken ct);

    /// board_read: one board; null when there is none with this id.
    Task<BoardMcpSnapshot?> ReadAsync(string boardId, CancellationToken ct);

    /// board_add_items: adds all of `items` as one undo batch, or none, and returns their new ids. An item's AssetPath
    /// is a checked local image: it is copied into the board's assets.
    Task<IReadOnlyList<string>> AddItemsAsync(string boardId, string batchId, IReadOnlyList<BoardMcpNewItem> items, CancellationToken ct);

    /// board_update_items: applies all of `updates` as one undo batch, or none, and returns the ids changed.
    Task<IReadOnlyList<string>> UpdateItemsAsync(string boardId, string batchId, IReadOnlyList<BoardMcpUpdate> updates, CancellationToken ct);

    /// board_delete_items: deletes exactly the listed ones and returns those that were there. Never more than the list
    /// (a deleted frame's cards stay): whether the user is asked depends on its length.
    Task<IReadOnlyList<string>> DeleteItemsAsync(string boardId, string batchId, IReadOnlyList<string> itemIds, CancellationToken ct);

    /// board_delete_items with clearAll (approved): empties the board, strokes too, and returns the ids deleted.
    Task<IReadOnlyList<string>> ClearBoardAsync(string boardId, string batchId, CancellationToken ct);

    /// board_delete_items with deleteBoard (approved).
    Task DeleteBoardAsync(string boardId, string batchId, CancellationToken ct);

    /// board_export_frame: renders a frame (null: the whole board) and returns the PNG's file name (never a path).
    Task<string> ExportFrameAsync(string boardId, string? frameId, CancellationToken ct);

    /// lab_list: the finished 디자인 실험실 sessions, newest first (the lab folder is only read; nothing is run).
    Task<IReadOnlyList<BoardMcpLabSession>> ListLabAsync(CancellationToken ct);

    /// board_add_lab_results: a finished session's results placed as one framed bundle of cards in one undo batch →
    /// their ids, the frame's first. Throws BoardMcpException for a session that is not there or has nothing to place.
    Task<IReadOnlyList<string>> AddLabResultsAsync(string boardId, string batchId, string sessionId, CancellationToken ct);
}

/// A refusal or failure whose message goes back to the agent as the tool's error.
internal sealed class BoardMcpException : Exception
{
    public BoardMcpException(string message) : base(message) { }
}

/// A destructive delete waiting for the user. ItemIds is what would go (everything on the board for a whole board or a
/// clear); Reason is the line to show, in the interface language.
internal sealed record BoardDeleteAsk(string BoardId, IReadOnlyList<string> ItemIds, bool DeleteBoard, string Reason);

/// A change the agent made, for the notice whose button undoes the batch.
internal sealed record BoardUndoNotice(string BoardId, string BatchId, string Summary, int AffectedCount);

/// What a write did. ItemIds is empty when the whole board was deleted.
internal sealed record BoardMcpWrite(string BatchId, IReadOnlyList<string> ItemIds, int Count);

/// A finished lab session as lab_list shows it: Kind is the kind's key ("image-prompt"), ResultFiles its result files'
/// names only (never a folder).
internal sealed record BoardMcpLabSession(string Id, string Kind, string Title, DateTimeOffset Created, IReadOnlyList<string> ResultFiles);

internal sealed record BoardMcpSummary(string Id, string Title, DateTimeOffset UpdatedAt, int ItemCount, bool IsOpen);

/// A board as an agent sees it. No type here has a field for a local path: a file pin shows its name only.
internal sealed record BoardMcpSnapshot(string Id, string Title, DateTimeOffset UpdatedAt)
{
    public string? OverviewMarkdown { get; init; }
    public IReadOnlyList<BoardMcpFrame> Frames { get; init; } = [];
    public IReadOnlyList<BoardMcpItem> Items { get; init; } = [];
    public IReadOnlyList<BoardMcpLink> Links { get; init; } = [];
    public IReadOnlyList<BoardMcpComment> Comments { get; init; } = [];
}

internal sealed record BoardMcpFrame(string Id, string Title, double X, double Y, double W, double H);

internal sealed record BoardMcpItem(string Id, string Kind, double X, double Y, double W, double H)
{
    public string? FrameId { get; init; }
    public string? Title { get; init; }
    public string? Text { get; init; }
    public string? Markdown { get; init; }
    public IReadOnlyList<string>? Palette { get; init; }
    public IReadOnlyList<string>? AssetHashes { get; init; }
    public string? FileName { get; init; }
    public string? SourceUrl { get; init; }

    /// A live card's A2UI surface id.
    public string? SurfaceId { get; init; }

    /// A live card's data model (a JSON object).
    public JsonElement? Data { get; init; }
}

internal sealed record BoardMcpLink(string Id, string FromId, string ToId);

internal sealed record BoardMcpComment(string Id, string? ItemId, string Author, string Text, bool Resolved);

/// One entry of board_add_items. Kind is one of BoardMcpPolicy.Kinds; a position or size left out is the board's to pick.
internal sealed record BoardMcpNewItem
{
    public string Kind { get; init; } = "";
    public double? X { get; init; }
    public double? Y { get; init; }
    public double? W { get; init; }
    public double? H { get; init; }
    public string? FrameId { get; init; }
    public string? Title { get; init; }
    public string? Text { get; init; }
    public string? Markdown { get; init; }
    public IReadOnlyList<string>? Palette { get; init; }
    public string? AssetPath { get; init; }
    public string? ImageUrl { get; init; }
    public string? SourceUrl { get; init; }
    public string? Stamp { get; init; }
    public string? FromId { get; init; }
    public string? ToId { get; init; }
}

/// One entry of board_update_items: only what is not null changes. An empty FrameId takes the item out of its frame.
internal sealed record BoardMcpUpdate
{
    public string Id { get; init; } = "";
    public double? X { get; init; }
    public double? Y { get; init; }
    public double? W { get; init; }
    public double? H { get; init; }
    public string? FrameId { get; init; }
    public string? Title { get; init; }
    public string? Text { get; init; }
    public string? Markdown { get; init; }
}
