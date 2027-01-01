using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;
using Microsoft.Win32;

namespace Bloom.Ui.Board;

/// What the board list and the head's menu do: show another board here, make, name, export, import, delete one and
/// take it back.
internal sealed partial class BoardRoom : IBoardShelf
{
    public string ShownId => page.BoardId;

    /// What opening, reading or moving a board's files can fail with.
    private static bool IsBoardFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException or ObjectDisposedException;

    private static string NotSaved => Tr("변경 내용을 저장하지 못했습니다. 다시 시도하세요.", "Could not save the change. Please try again.");

    /// A board that is shared or that its AI is working on: letting its page go would stop that.
    internal static bool IsBusy(BoardPage page) => page.State.Manager.IsShared(page.BoardId) || page.AiAtWork;

    /// A busy board stays shown in a window, and the other board gets a window of its own; so does a board another place
    /// has.
    public void ShowBoard(string boardId)
    {
        if (closed || boardId == ShownId) return;
        var holder = BoardOwners.PlaceOf(boardId);
        if (holder is null ? IsBusy(page) && !place.KeepsBehind : !ReferenceEquals(holder, place)) OpenInNewWindow(boardId);
        else SwapTo(boardId, release: true);
    }

    /// `boardId` in the place of the board shown now. False when it cannot be opened, or the shown one's last edit
    /// cannot be written: the shown one stays. `release`: the last board is closed, or kept behind while it is busy;
    /// false when the caller goes on with it (deleting it).
    private bool SwapTo(string boardId, bool release)
    {
        BoardPage last = page, next;
        bool resumed;
        try
        {
            if (!CommitPendingEdits())
            {
                last.Say(NotSaved);
                side.Refresh();
                return false;
            }
            var kept = place.TakeBack(boardId);
            resumed = kept is not null;
            next = kept ?? new BoardPage(manager, boardId, viewerHtmlProvider);
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board open", e);
            last.Say(Tr("보드를 열지 못했습니다", "Could not open the board"));
            side.Refresh();
            return false;
        }
        if (!resumed) next.State.SetChatOpen(last.State.ChatOpen, last.State.ChatTab);

        bool behind = release && place.KeepsBehind && IsBusy(last);
        long updatedAt = last.State.Doc.Meta.UpdatedAt;
        BoardOwners.Take(next, place);
        if (!behind) BoardOwners.LetGo(last);
        page = next;
        PlacePage(next);
        side.Follow(next);
        LeavePage(last, kept: behind);
        next.Restyle();
        Share();
        OnTitleChanged();
        side.Refresh();
        if (behind) place.SetAside(last);
        else if (release) _ = BoardOwners.ReleaseAsync(manager, last.BoardId, updatedAt);
        manager.Lab.Refresh(); // its lab task cards catch up with sessions that moved on while it was closed
        return true;
    }

    public void OpenInNewWindow(string boardId)
    {
        try
        {
            BoardWindow.Open(manager, boardId, viewerHtmlProvider);
            manager.Lab.Refresh(); // as in SwapTo
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board open", e);
            page.Say(Tr("보드를 열지 못했습니다", "Could not open the board"));
        }
    }

    public void NewBoard()
    {
        if (CreateBoard() is not { } id) return;
        ShowBoard(id);
        BoardOwners.PlaceOf(id)?.Room?.NameNewBoard();
    }

    private string? CreateBoard()
    {
        try
        {
            return manager.Create(Tr("새 보드", "New Board")).Id;
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board create", e);
            page.Say(Tr("새 보드를 만들지 못했습니다. 보드 폴더에 쓸 수 있는지 확인하세요.", "Could not create a new board. Check that the boards folder can be written to."));
            return null;
        }
    }

    /// The name of the board just made, ready to be typed over: in the list, or in the head while the side is away.
    private void NameNewBoard()
    {
        if (SideShown) side.BeginRename(ShownId);
        else page.BeginRename();
    }

    public async void RenameBoard(string boardId, string title)
    {
        try
        {
            await manager.RenameBoardAsync(boardId, title);
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board rename", e);
            page.Say(Tr("보드 이름을 바꾸지 못했습니다", "Could not rename the board"));
        }
        if (!closed) side.Refresh();
    }

    public void OpenFolder(string boardId)
    {
        if (manager.Store.Find(boardId) is not null) Launch.Open(manager.Store.BoardDir(boardId));
    }

    public async void DeleteBoard(string boardId)
    {
        if (manager.Store.Find(boardId) is null)
        {
            side.Refresh();
            return;
        }
        if (manager.IsShared(boardId) && !AskToDeleteShared()) return;
        await DeleteAsync(boardId);
    }

    private async Task DeleteAsync(string boardId)
    {
        await manager.ArrivalsAsync(boardId); // files still being copied in go with the board, and come back with it
        if (closed) return;
        if (manager.Store.Find(boardId) is null || manager.IsClosing(boardId)) // deleted meanwhile
        {
            side.Refresh();
            return;
        }
        if (BoardOwners.PageOf(boardId)?.CommitPendingEdits() == false)
        {
            page.Say(NotSaved);
            side.Refresh();
            return;
        }

        string name = manager.ListLive().Find(b => b.Id == boardId) is { } entry ? BoardListRow.NameOf(entry) : "";
        var picture = side.List.PictureOf(boardId);
        bool wasShown = boardId == ShownId;
        if (wasShown && (NextTo(boardId) is not { } next || !SwapTo(next, release: false))) return;
        // another place has it, and lets it go with the board: nothing more is taken there while the share comes down
        var other = BoardOwners.PageOf(boardId);
        if (other is not null) other.IsEnabled = false;
        try
        {
            if (await manager.TrashBoardAsync(boardId) is { } trashed && !closed)
                side.OfferBack(name, picture, () => _ = RestoreAsync(trashed, wasShown));
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board delete", e);
            if (other is not null) other.IsEnabled = true;
            if (!closed) page.Say(Tr("보드를 삭제하지 못했습니다", "Could not delete the board"));
        }
        if (!closed) side.Refresh();
    }

    /// The board shown once `boardId` is deleted: the latest other one no place has, else a new one.
    private string? NextTo(string boardId) =>
        manager.List().FirstOrDefault(b => b.Id != boardId && BoardOwners.PlaceOf(b.Id) is null)?.Id ?? CreateBoard();

    private async Task RestoreAsync(BoardTrashed trashed, bool show)
    {
        bool back = false;
        try
        {
            back = await manager.RestoreBoardAsync(trashed);
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board restore", e);
        }
        if (closed) return;
        side.Refresh();
        if (!back) page.Say(Tr("보드를 되돌리지 못했습니다", "Could not bring the board back"));
        else if (show) ShowBoard(trashed.Entry.Id);
    }

    private bool AskToDeleteShared() =>
        ConfirmWindow.Ask(
            place.Window,
            Tr("공유 중인 보드 삭제", "Delete shared board"),
            Tr("공유를 중지하고 보드를 삭제합니다.", "Sharing stops and the board is deleted."),
            MessageBoxResult.Cancel,
            (Tr("공유 중지 후 삭제", "Stop sharing and delete"), MessageBoxResult.OK, ButtonTone.Danger),
            (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain)) == MessageBoxResult.OK;

    /// QA: 삭제 in a row's menu, done once the board is in the trash.
    internal Task DeleteForQaAsync(string boardId) => DeleteAsync(boardId);

    public void ExportBoard(string boardId)
    {
        if (manager.ListLive().Find(b => b.Id == boardId) is not { } board) return;
        var dialog = new SaveFileDialog
        {
            Title = Tr("보드를 파일로 내보내기", "Export the board to a file"),
            Filter = Tr("Bloom 보드 패키지|*.bloomboard", "Bloom board package|*.bloomboard"),
            DefaultExt = BoardPackage.FileExtension,
            FileName = SafeFileName(board.Title) + BoardPackage.FileExtension,
        };
        if (dialog.ShowDialog(place.Window) != true) return;

        try
        {
            if (manager.IsOpen(boardId)) manager.Open(boardId).SaveSnapshot();
            manager.Store.ExportPackage(boardId, dialog.FileName);
            page.Say(Tr("보드를 파일로 내보냈습니다", "Exported the board to a file"));
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board export package", e);
            ConfirmWindow.Tell(place.Window, Tr("내보내기 실패", "Export failed"), Tr("보드 패키지를 내보내지 못했습니다.", "Could not export the board package."));
        }
    }

    public void ImportBoard()
    {
        var dialog = new OpenFileDialog
        {
            Title = Tr("파일에서 보드 불러오기", "Import a board from a file"),
            Filter = Tr("Bloom 보드 패키지|*.bloomboard|모든 파일|*.*", "Bloom board package|*.bloomboard|All files|*.*"),
        };
        if (dialog.ShowDialog(place.Window) != true) return;

        try
        {
            BoardSession imported = manager.Store.ImportPackage(dialog.FileName, manager.ActorId);
            string id = imported.Id;
            imported.Close();
            ShowBoard(id);
        }
        catch (Exception e) when (IsBoardFailure(e))
        {
            Log.Error("board import package", e);
            ConfirmWindow.Tell(place.Window, Tr("불러오기 실패", "Import failed"), Tr("보드 패키지를 불러오지 못했습니다.", "Could not import the board package."));
        }
    }

    private static string SafeFileName(string? raw)
    {
        const string Unnamed = "board";
        string title = string.IsNullOrWhiteSpace(raw) ? Unnamed : raw.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new([.. title.Select(ch => Array.IndexOf(invalid, ch) >= 0 ? '_' : ch)]);
        return string.IsNullOrWhiteSpace(cleaned) ? Unnamed : cleaned;
    }
}
