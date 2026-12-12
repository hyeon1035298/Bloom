using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Board.A2ui;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Board.App;

/// The board AI's live surfaces in its chat (board_ui with target "chat"): one file each in boards\<id>\ai\ui (this PC
/// only, never shared, apart from the board's undo), and a line in the AI stream (author BoardAiCoordinator.UiAuthorId,
/// id UiMessagePrefix + surface id) that points to it. The user's input on a bubble writes the file; its agent buttons
/// go to the board AI like a card's (BoardUiEvents.SendFromChat); MoveToBoard makes it a card and leaves the file only
/// the card's id, so one surface never lives in two places.
internal sealed class BoardUiChatStore
{
    public const string Folder = "ui";
    public const string FileExtension = ".json";

    /// A chat surface id is a file name and part of its chat line's id: letters, digits, - and _, short enough for both.
    public const int MaxSurfaceIdLength = BoardChatLog.MaxIdLength - 3;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private readonly BoardManager manager;
    private readonly object gate = new();

    public BoardUiChatStore(BoardManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
    }

    /// A chat surface changed (raised on the thread that changed it).
    public event Action<BoardUiChatChanged>? Changed;

    public static bool IsSurfaceId(string? id) =>
        id is { Length: > 0 and <= MaxSurfaceIdLength } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// The surface an AI stream line shows; null for any other line.
    public static string? SurfaceIdOf(BoardChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.AuthorId == BoardAiCoordinator.UiAuthorId && message.Id.StartsWith(BoardAiCoordinator.UiMessagePrefix, StringComparison.Ordinal)
            ? message.Id[BoardAiCoordinator.UiMessagePrefix.Length..]
            : null;
    }

    /// The surface as kept; null when there is none (never made, removed, or the file is unreadable).
    public BoardUiChatSurface? Find(string boardId, string surfaceId)
    {
        if (!IsSurfaceId(surfaceId)) return null;
        string file;
        try
        {
            file = FileOf(boardId, surfaceId);
        }
        catch (Exception e) when (e is KeyNotFoundException or ObjectDisposedException)
        {
            return null;
        }
        lock (gate)
        {
            try
            {
                return File.Exists(file) ? JsonSerializer.Deserialize<BoardUiChatSurface>(File.ReadAllBytes(file), Json) : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Log.Error("board ui chat read", e);
                return null;
            }
        }
    }

    /// The user's input on a bubble: the whole new data model (A2uiSurfaceState.Write's result). False when the surface
    /// is gone or moved, or the data passes a limit.
    public bool WriteData(string boardId, string surfaceId, JsonObject data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (Find(boardId, surfaceId) is not { Moved: false } surface) return false;
        try
        {
            A2uiJson.CheckData(data);
        }
        catch (A2uiException)
        {
            return false;
        }
        Save(boardId, surface with { Data = BoardJson.Parse(data.ToJsonString()) });
        return true;
    }

    /// The user's 보드로 보내기: the surface becomes a live card at (x, y), as the user's own step (ApplyLocal: on the
    /// Ctrl+Z stack, shared), and the file keeps only the card's id. Returns the card's id; null when the surface is gone
    /// or moved already. A card on the board with the same surface id already gives this one a new id.
    public string? MoveToBoard(string boardId, string surfaceId, double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("x and y must be finite.");
        if (Find(boardId, surfaceId) is not { Moved: false } surface) return null;
        string? itemId = null;
        var ops = manager.Read(boardId, session =>
        {
            var doc = session.Snapshot();
            string id = BoardUiSurfaces.LiveCard(doc, surface.SurfaceId) is null ? surface.SurfaceId : surface.SurfaceId + "-" + BoardOpFactory.NewId()[..8];
            var ui = new BoardUi
            {
                SurfaceId = id,
                CatalogId = surface.CatalogId ?? "",
                Title = surface.Title,
                Components = surface.Components ?? BoardJson.EmptyArray,
                Data = surface.Data ?? BoardJson.EmptyObject,
                SendDataModel = surface.SendDataModel,
                Agent = BoardUi.AgentBoard,
                Images = new Dictionary<string, string>(surface.Images, StringComparer.Ordinal),
            };
            var card = BoardUiOps.NewCard(ui, x, y, BoardUiSurfaces.DefaultWidth, BoardUiSurfaces.DefaultHeight);
            card.Z = new BoardPlacement(doc).NextZ();
            itemId = card.Id;
            return new[] { session.Ops.UpsertItem(card) };
        });
        manager.ApplyLocal(boardId, ops);
        Save(boardId, new BoardUiChatSurface { SurfaceId = surface.SurfaceId, Title = surface.Title, CreatedAt = surface.CreatedAt, MovedToItemId = itemId });
        return itemId;
    }

    /// Writes the surface's file (the board AI's board_ui, the user's input, a move) and tells the listeners.
    internal void Save(string boardId, BoardUiChatSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (!IsSurfaceId(surface.SurfaceId)) throw new ArgumentException("not a chat surface id", nameof(surface));
        string file = FileOf(boardId, surface.SurfaceId);
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicFile.WriteBytes(file, JsonSerializer.SerializeToUtf8Bytes(surface, Json), durable: false);
        }
        BoardManager.Raise(Changed, new BoardUiChatChanged(boardId, surface.SurfaceId));
    }

    /// The board AI's deleteSurface: the file goes (its chat line stays and shows nothing). False when there was none.
    internal bool Remove(string boardId, string surfaceId)
    {
        if (!IsSurfaceId(surfaceId)) return false;
        string file = FileOf(boardId, surfaceId);
        lock (gate)
        {
            if (!File.Exists(file)) return false;
            File.Delete(file);
        }
        BoardManager.Raise(Changed, new BoardUiChatChanged(boardId, surfaceId));
        return true;
    }

    private string FileOf(string boardId, string surfaceId) =>
        Path.Combine(manager.BoardDir(boardId), BoardAiCoordinator.AiChatFolder, Folder, surfaceId + FileExtension);
}
