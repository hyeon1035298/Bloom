using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Board.Core;

namespace Bloom.Board.App;

/// The boards as a list: deleted to the trash and brought back, renamed without being shown.
internal sealed partial class BoardManager
{
    /// A folder may be held for a moment by something just reading a file in it (a picture decoded, a virus scan): the
    /// move is tried this many times, MoveWaitMs apart. Three seconds in all: on a busy PC the board's small picture is
    /// drawn slowly, with the pictures it reads held open.
    private const int MoveTries = 50, MoveWaitMs = 60;

    /// Deletes a listed board: its share and AI stop, it leaves the index, and a board kept in boards\<id> moves to
    /// boards\.trash (a folder the user picked is only unlisted). False when there is no such board.
    public async Task<bool> DeleteBoardAsync(string boardId) => await TrashBoardAsync(boardId).ConfigureAwait(false) is not null;

    /// The boards as they stand, latest first: an open one's name, time and card count are its session's, which the
    /// index learns only when the board is saved.
    public List<BoardIndexEntry> ListLive()
    {
        var list = Store.List();
        foreach (var entry in list)
        {
            if (TryEntry(entry.Id) is not { } live) continue;
            BoardDoc doc = live.Session.Snapshot();
            entry.Title = doc.Meta.Title;
            entry.UpdatedAt = doc.Meta.UpdatedAt;
            entry.ItemCount = doc.Items.Count(i => i.DeletedAt is null);
        }
        return [.. list.OrderByDescending(e => e.UpdatedAt)];
    }

    /// A listed board as it stands, without opening it: an open one's state, else what its files hold. Null when it is
    /// not listed or cannot be read.
    public BoardDoc? Peek(string boardId)
    {
        if (TryEntry(boardId) is { } entry) return entry.Session.Snapshot();
        if (!BoardStore.IsValidId(boardId) || Store.Find(boardId) is null) return null;
        try
        {
            string dir = Store.BoardDir(boardId);
            var reducer = new BoardReducer(BoardStore.ReadDoc(dir, boardId));
            reducer.ApplyAll(BoardStore.ReadOps(dir));
            return reducer.Snapshot();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// DeleteBoardAsync, with what RestoreBoardAsync takes to undo it; null when there is no such board. When its folder
    /// cannot be moved the board stays on the list and the error is thrown.
    public async Task<BoardTrashed?> TrashBoardAsync(string boardId)
    {
        ThrowIfDisposed();
        if (!BoardStore.IsValidId(boardId) || Store.Find(boardId) is null) return null;
        string dir = Store.BoardDir(boardId);
        await ArrivalsAsync(boardId).ConfigureAwait(false);
        await CloseAsync(boardId).ConfigureAwait(false);
        if (Store.Find(boardId) is not { } listed) return null; // read after the close, which writes its last state
        if (listed.LinkedPath is null && File.Exists(Path.Combine(dir, BoardStore.BoardFileName))) BoardStore.ReadDoc(dir, boardId);
        Store.Unlist(boardId);
        if (listed.LinkedPath is not null || !Directory.Exists(dir)) return new BoardTrashed(listed, null);

        string folder;
        try
        {
            folder = await ToTrashAsync(boardId, dir).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Store.Relist(listed);
            throw;
        }
        return new BoardTrashed(listed, folder);
    }

    /// Takes a board out of the trash and lists it again, as it was. False when it is no longer there or its id is
    /// taken meanwhile.
    public async Task<bool> RestoreBoardAsync(BoardTrashed trashed)
    {
        ArgumentNullException.ThrowIfNull(trashed);
        ThrowIfDisposed();
        string id = trashed.Entry.Id;
        if (!BoardStore.IsValidId(id) || Store.Find(id) is not null) return false;
        if (trashed.Folder is { } folder)
        {
            string dir = Path.Combine(Store.RootDir, id);
            if (!Directory.Exists(folder)) return false;
            if (Directory.Exists(dir))
            {
                if (File.Exists(Path.Combine(dir, BoardStore.BoardFileName))) return false;
                // no board in it: a picture the AI was fetching, or a small one being drawn, was written after the board
                // had gone and made the folder again
                await ToTrashAsync(id, dir).ConfigureAwait(false);
            }
            await MoveAsync(folder, dir).ConfigureAwait(false);
        }
        Store.Relist(trashed.Entry);
        return true;
    }

    /// Moves a board's folder into the trash under a name of its own there, which it returns.
    private async Task<string> ToTrashAsync(string boardId, string dir)
    {
        string trash = Path.Combine(Store.RootDir, TrashFolder);
        string stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        string folder = Path.Combine(trash, boardId + "-" + stamp);
        Directory.CreateDirectory(trash);
        await MoveAsync(dir, folder).ConfigureAwait(false);
        return folder;
    }

    /// Names a listed board. One that is not open is opened for it and closed again.
    public async Task RenameBoardAsync(string boardId, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        bool wasOpen = IsOpen(boardId);
        ApplyLocal(boardId, [Open(boardId).Ops.SetTitle(title.Trim())]);
        if (!wasOpen) await CloseAsync(boardId).ConfigureAwait(false);
    }

    private static async Task MoveAsync(string from, string to)
    {
        for (int i = 1; ; i++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (IOException) when (i < MoveTries)
            {
                await Task.Delay(MoveWaitMs).ConfigureAwait(false);
            }
        }
    }
}
