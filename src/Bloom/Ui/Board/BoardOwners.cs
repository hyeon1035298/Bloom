using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// Which board has a page, and where: a board has one page at most, in a board window or in the launcher. Everyone who
/// opens a board, asks about one or lets one go goes by this.
internal static class BoardOwners
{
    private sealed record Holding(BoardPage Page, IBoardPlace Place)
    {
        /// Not a page its place only keeps.
        public bool Shown => ReferenceEquals(Place.Room?.Page, Page);
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Holding> Held = new(StringComparer.Ordinal);

    /// CloseAll is closing the boards: nothing is asked, and the caller stops them itself.
    public static bool ClosingAll { get; private set; }

    /// `place` has the page from now on, whoever had it.
    public static void Take(BoardPage page, IBoardPlace place)
    {
        lock (Gate) Held[page.BoardId] = new Holding(page, place);
        BoardApprovals.Register(page.State.Manager);
    }

    /// The page is gone.
    public static void LetGo(BoardPage page)
    {
        var manager = page.State.Manager;
        bool last;
        lock (Gate)
        {
            if (Held.TryGetValue(page.BoardId, out var current) && ReferenceEquals(current.Page, page)) Held.Remove(page.BoardId);
            last = !Held.Values.Any(h => ReferenceEquals(h.Page.State.Manager, manager));
        }
        if (last) BoardApprovals.Unregister(manager);
    }

    public static IBoardPlace? PlaceOf(string boardId) => Of(boardId)?.Place;

    public static BoardPage? PageOf(string boardId) => Of(boardId)?.Page;

    /// The page of a board that a window is about to show, taken out of the place that has it; null when there is none
    /// or the board stays where it is (it is in a window).
    public static BoardPage? GiveUp(string boardId) => PlaceOf(boardId)?.GiveUp(boardId);

    private static Holding? Of(string boardId)
    {
        lock (Gate) return Held.GetValueOrDefault(boardId);
    }

    private static List<Holding> All
    {
        get
        {
            lock (Gate) return [.. Held.Values];
        }
    }

    /// The places that have a board, each once.
    public static IReadOnlyList<IBoardPlace> Places => [.. All.Select(h => h.Place).Distinct()];

    /// The place in front, when it shows a board. UI thread.
    public static IBoardPlace? ActivePlace => All.Find(h => h.Shown && h.Place.Window.IsActive)?.Place;

    /// The board in front: the active window's, else any one shown; null when none is. UI thread.
    public static string? FrontBoardId => (ActivePlace?.Room ?? All.Find(h => h.Shown)?.Place.Room)?.ShownId;

    /// The window a question belongs to: the board's, else any board's; none for QA's off-screen windows.
    public static Window? OwnerFor(string boardId)
    {
        if (BoardWindow.OffScreenForQa) return null;
        return Of(boardId)?.Place.Window is { IsVisible: true } window
            ? window
            : All.Select(h => h.Place.Window).FirstOrDefault(w => w.IsVisible);
    }

    /// A frame's PNG through the page the board has (the renderer lives there); null when it has none.
    public static Task<string>? TryExportFrameAsync(BoardFrameExport request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PageOf(request.BoardId)?.Surface.ExportFrameAsync(request, ct); // goes to the page's thread itself, `ct` with it
    }

    /// A board goes with the page that showed it, so no share or AI run is left going with nothing to show it. The UI
    /// thread is not held while the share comes down; a page made for the board meanwhile keeps it open. `updatedAt`: the
    /// board's last change as its page knew it, for its small picture.
    public static async Task ReleaseAsync(BoardManager manager, string boardId, long updatedAt)
    {
        try
        {
            manager.Ai.StopBoard(boardId);
            await manager.StopShareAsync(boardId);
            await manager.ArrivalsAsync(boardId); // files still being copied in are placed before the board closes
            if (PlaceOf(boardId) is null) await manager.CloseAsync(boardId);
            BoardCovers.Renew(manager, boardId, Math.Max(updatedAt, manager.Store.Find(boardId)?.UpdatedAt ?? 0));
        }
        catch (Exception e)
        {
            Log.Error("board close", e);
        }
    }

    /// Closes every board, in windows and in the launcher (a quit, 설정 › 데이터's 보드 지우기); each is saved as its own
    /// close does. A shared one is not asked about, and the shares and sessions are left to the caller, which stops them
    /// all and waits (BoardManager.DisposeAsync). UI thread.
    public static void CloseAll()
    {
        bool before = ClosingAll;
        ClosingAll = true;
        try
        {
            foreach (var place in Places) place.CloseBoards();
        }
        finally
        {
            ClosingAll = before;
        }
    }
}
