using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Board.Host;
using Bloom.Board.Mcp;
using Bloom.Board.WebViewer;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui.Board;

namespace Bloom.App;

/// Bloom Board in the running Bloom (설정 › 기능 › 보드): the boards' manager, made the first time something asks for it
/// (a board opened, the search's 보드, the home block, the board MCP), never a window or a picture at the start; the
/// board MCP (`Bloom.exe --board-mcp`, its own pipe: ADR 0003) listening while the feature is on; and what the entry
/// points call (the search, Bloom Lens, the home block, the shortcut, a .bloomboard or a share link handed over).
internal sealed partial class Host
{
    /// How long a quit or 보드 지우기 waits for the shares and the board MCP to stop.
    private static readonly TimeSpan BoardStopWait = TimeSpan.FromSeconds(5);

    /// How long a quit lets files still being copied onto a board go on. Short: Windows gives the whole of a sign-out about
    /// five seconds, and the chats are written after the boards.
    private static readonly TimeSpan BoardArrivalWait = TimeSpan.FromSeconds(2);

    /// The longest image header read for its size (a JPEG's size can sit after its metadata).
    private const int ImageHeadBytes = 1 << 20;

    /// The file beside the boards that keeps this Bloom's author id (a name starting with '.' is never a board).
    private const string ActorFile = ".actor";

    private BoardManager? boards;

    /// The boards' folder: the boards, .trash (deleted ones) and .share (a share's uploads in waiting); it follows --data.
    /// Nothing here makes it (the store does when the boards are first asked for).
    public static string BoardsDir => Path.Combine(Paths.Local, "boards");

    /// The boards, made the first time they are asked for. UI thread.
    public BoardManager Boards => boards ??= new BoardManager(new BoardStore(BoardsDir), BoardActor(), new BoardManagerOptions
    {
        FrameExporter = ExportBoardFrame,
        StartLab = StartBoardLab,
        OpenLab = OpenLabSession,
        StopLab = StopLabSession,
        AiRunner = Opt.CaptureDir is null ? null : QaBoardAiRunner.Shared,
    });

    /// The board MCP listens while 보드 is on (설정 › 기능) and stops when it is switched off.
    public void SyncBoardMcp()
    {
        if (Features.On("board")) Boards.StartMcp();
        else boards?.StopMcp();
    }

    /// The board's window, made or brought forward; null when the board can't be read (said on a card).
    public BoardWindow? OpenBoard(string boardId)
    {
        try
        {
            EcoMode.Off();
            var page = BoardOwners.GiveUp(boardId); // before the launcher hides, which would close it
            Window?.Dismiss();
            var window = BoardWindow.Open(Boards, boardId, BoardWebViewerAssets.GetHtml, page);
            Boards.Lab.Refresh(); // its lab task cards catch up with sessions that moved on while it was closed
            Log.Write("board: opened");
            return window;
        }
        catch (Exception e) when (IsOpenFailure(e))
        {
            BoardNotOpened(e);
            return null;
        }
    }

    /// A new board (`title`, else 새 보드), open in its window; its id, or null when it couldn't be made.
    public string? CreateAndOpenBoard(string? title = null)
    {
        if (NewBoardId(string.IsNullOrWhiteSpace(title) ? Tr("새 보드", "New Board") : title.Trim()) is not { } id) return null;
        OpenBoard(id);
        return id;
    }

    /// A board just made, not shown yet; null when it couldn't be made (said on a card).
    private string? NewBoardId(string name)
    {
        try
        {
            return Boards.Create(name).Id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board create", e);
            BoardFailed(Tr("새 보드를 만들지 못했습니다. 보드 폴더에 쓸 수 있는지 확인하세요.", "Could not create a new board. Check that the boards folder can be written to."));
            return null;
        }
    }

    /// The board shortcut and 보드 command: the board in front, else the latest, else a new one.
    public void OpenRecentBoard()
    {
        if (RecentBoardId() is { } id) OpenBoard(id);
        else CreateAndOpenBoard();
    }

    /// The rail's 보드: the board the launcher kept going, else the one the shortcut opens, in the launcher's own view. One
    /// that a window has comes forward there.
    public void ShowRecentBoard()
    {
        if ((Window.KeptBoardId ?? RecentBoardId() ?? NewBoardId(Tr("새 보드", "New Board"))) is not { } id) return;
        try
        {
            EcoMode.Off();
            Window.ShowBoard(Boards, id);
            Boards.Lab.Refresh(); // as in OpenBoard
            Log.Write("board: opened in the launcher");
        }
        catch (Exception e) when (IsOpenFailure(e))
        {
            BoardNotOpened(e);
        }
    }

    /// What opening a board can fail with, and what is said then.
    private static bool IsOpenFailure(Exception e) =>
        e is KeyNotFoundException or IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException;

    private static void BoardNotOpened(Exception e)
    {
        Log.Error("board open", e);
        BoardFailed(Tr("보드를 열지 못했습니다. 보드 파일이 없거나 읽을 수 없습니다.", "Could not open the board. Its files are missing or unreadable."));
    }

    /// The board in front, else the latest; null when there is none.
    private string? RecentBoardId() => BoardOwners.FrontBoardId ?? LatestBoardId();

    /// The board changed last; null when there is none.
    private string? LatestBoardId()
    {
        var listed = Boards.List();
        return listed.Count > 0 ? listed[0].Id : null;
    }

    /// A .bloomboard (Explorer's 연결 프로그램, the search) as a new board, open; false when it isn't one.
    public bool ImportBoardPackage(string path)
    {
        string id;
        try
        {
            var imported = Boards.Store.ImportPackage(path, Boards.ActorId);
            id = imported.Id;
            imported.Close(); // the manager opens it again as one of its own
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or BoardFileTooLargeException or System.Text.Json.JsonException)
        {
            Log.Error("board import", e);
            BoardFailed(Tr("보드 패키지를 불러오지 못했습니다. 손상되었거나 .bloomboard 파일이 아닙니다.", "Could not import the board package. It is damaged or not a .bloomboard file."));
            return false;
        }
        Log.Write("board: imported a package");
        return OpenBoard(id) is not null;
    }

    /// Bloom Lens' 보드로 보내기: the picture as an image card on `boardId`, else the board in front, else the latest, else a
    /// new one, to the right of what is there; the board opens with the card in view. False when it didn't go.
    public bool SendImageToBoard(string imagePath, string? boardId = null)
    {
        string? target = boardId ?? RecentBoardId();
        try
        {
            target ??= Boards.Create(Tr("새 보드", "New Board")).Id;
            string itemId = AddImageCard(Boards, target, imagePath);
            OpenBoard(target)?.FocusItem(itemId);
            Log.Write("board: image sent");
            return true;
        }
        catch (Exception e) when (e is KeyNotFoundException or IOException or UnauthorizedAccessException or BoardFileTooLargeException)
        {
            Log.Error("board send image", e);
            BoardFailed(Tr("그림을 보드로 보내지 못했습니다.", "Could not send the image to the board."));
            return false;
        }
    }

    /// The picture copied into the board's assets and placed as an image card (one step of the user's Ctrl+Z); its id.
    internal static string AddImageCard(BoardManager manager, string boardId, string imagePath)
    {
        string dir = manager.BoardDir(boardId);
        string extension = BoardAssets.NormalizeExtension(Path.GetExtension(imagePath));
        string sha = BoardAssets.CopyIn(dir, imagePath, extension, out _);
        var (w, h) = ImageSize(BoardAssets.AssetPath(dir, sha, extension));
        var palette = BoardImagePalette.Of(BoardAssets.AssetPath(dir, sha, extension));
        string itemId = "";
        var ops = manager.Read(boardId, session =>
        {
            const double MaxSide = 480, MinW = 140, MinH = 100;
            double scale = Math.Max(w, h) > MaxSide ? MaxSide / Math.Max(w, h) : 1;
            var item = BoardItem.Create(BoardItemKind.Image, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            item.W = Math.Max(MinW, Math.Round(w * scale));
            item.H = Math.Max(MinH, Math.Round(h * scale));
            var place = new BoardPlacement(session.Snapshot());
            (item.X, item.Y) = place.Next(item.W, item.H, null);
            item.Z = place.NextZ();
            item.Image!.AssetHash = sha;
            item.Image.Extension = extension;
            item.Image.OriginalWidth = w;
            item.Image.OriginalHeight = h;
            item.Image.PaletteHex = palette;
            itemId = item.Id;
            return (IReadOnlyList<BoardOp>)[session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())];
        });
        manager.ApplyLocal(boardId, ops);
        return itemId;
    }

    /// A pasted share link (the web one or bloom://board/join): its board in the browser's web viewer, the key in the
    /// link's fragment only (never logged, never sent in a request). False when it isn't a share link.
    public bool OpenBoardShareUrl(string url)
    {
        if (!ShareLink.TryParse(url, out var link))
        {
            Log.Write("board: not a share link");
            return false;
        }
        if (!OpenSecretLink(link.Web))
        {
            BoardFailed(Tr("공유 보드를 열 브라우저를 찾지 못했습니다.", "No browser was found to open the shared board."));
            return false;
        }
        Log.Write("board: share link opened " + ShareLink.ForLog(link.WebWithoutKey));
        return true;
    }

    /// A share link handed over (`Bloom.exe bloom://board/join?…` or `--open <link>`, BoardLinkHandoff): refused while
    /// 보드 is off in 설정 › 기능.
    public bool OpenBoardLink(string link) => Features.On("board") && OpenBoardShareUrl(link);

    /// A file Explorer handed over that is a .bloomboard (Host.OpenHanded).
    public static bool IsBoardPackage(string path) => path.EndsWith(BoardPackage.FileExtension, StringComparison.OrdinalIgnoreCase);

    /// 설정 › 데이터's 보드 지우기: every board closes, the shares and the board MCP stop, the boards folder goes; the MCP
    /// listens again (an empty folder) while the feature is on. How many entries stayed.
    public async Task<int> ClearBoards()
    {
        BoardOwners.CloseAll();
        await StopBoardsAsync();
        int left = await Task.Run(() => DataWipe.Delete(BoardsDir));
        SyncBoardMcp();
        return left;
    }

    /// A quit, or 보드 지우기: every window closed (each saves its board), every share and AI run stopped, the board MCP
    /// stopped, every session closed; on a worker so nothing waits for the UI thread it holds.
    private Task StopBoardsAsync()
    {
        var manager = boards;
        boards = null;
        if (manager is null) return Task.CompletedTask;
        var stopping = Task.Run(() => manager.DisposeAsync().AsTask());
        return stopping.WaitAsync(BoardStopWait).ContinueWith(t =>
        {
            if (t.IsFaulted) Log.Write("board: stop " + t.Exception?.InnerException?.GetType().Name);
        }, TaskScheduler.Default);
    }

    /// WriteAndLetGo's step: what is on its way onto a board is placed, the boards close and stop before
    /// Bloom ends.
    private void LetGoOfBoards()
    {
        boards?.PlaceArrivals(BoardArrivalWait);
        BoardOwners.CloseAll();
        StopBoardsAsync().Wait(BoardStopWait + BoardStopWait);
    }

    /// board_export_frame: through the page of an open board (the renderer lives there); the agent is told when none is.
    private static Task<string> ExportBoardFrame(BoardFrameExport request, CancellationToken ct) =>
        BoardOwners.TryExportFrameAsync(request, ct) ?? throw new BoardMcpException("Exporting needs the board open in a Bloom window.");

    /// This Bloom's author id on its boards: a random id kept outside `boards\` so clearing boards leaves 0 bytes
    /// until the user creates a board (never the PC's or the user's name, as a share shows it to its guests).
    private static string BoardActor()
    {
        string file = Path.Combine(Paths.Local, ".board-actor");
        string legacy = Path.Combine(BoardsDir, ActorFile);
        foreach (string path in new[] { file, legacy })
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } kept && BoardStore.IsValidId(kept)) return kept;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("board actor", e);
            }
        }
        string made = "bloom-" + Guid.NewGuid().ToString("N")[..16];
        try
        {
            Directory.CreateDirectory(Paths.Local);
            AtomicFile.WriteText(file, made, durable: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board actor", e); // this run's id only
        }
        return made;
    }

    /// The picture's pixel size from its header (PNG, JPEG, GIF, WebP); 0 × 0 when it can't be read.
    private static (int W, int H) ImageSize(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            var head = new byte[(int)Math.Min(stream.Length, ImageHeadBytes)];
            stream.ReadExactly(head);
            return BoardWebImageFetcher.SniffImageExtension(head) is { } ext && BoardWebImageFetcher.TryReadSafeDimensions(head, ext, out int w, out int h) ? (w, h) : (0, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }

    /// A link that holds a secret (a share key in its fragment) in the browser links open in: the picked one, else the
    /// program Windows opens http links with, given the link as its argument, so a failed start logs the browser and
    /// never the link (Web.Open hands the link itself to ShellExecute, whose failure line names it). False: no browser.
    private static bool OpenSecretLink(string url)
    {
        string? exe = Browser.Web.Picked?.Exe ?? Native.Win32.AssocExecutable("http");
        if (exe is null || !File.Exists(exe))
        {
            Log.Write("board: no browser for a share link");
            return false;
        }
        Native.Win32.AllowSetForegroundWindow(-1);
        // a share link starts with its scheme, never "-", and holds no quote (ShareLink escapes its parts): one argument
        _ = Launch.Start(exe, "\"" + url + "\"");
        return true;
    }

    /// A board step that failed, said on a card.
    private static void BoardFailed(string why) => Notices.Result(false, Tr("보드", "Board"), why, null);
}
