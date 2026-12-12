using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Board.Mcp;

/// The rules of ADR 0003 between an outside agent and the boards. Six board tools, two lab tools (the 디자인 실험실
/// folder read, its results placed on a board; never a run, never a delete) and three live-card tools (BoardMcpPolicy.Ui)
/// and no other; reads and non-destructive writes go through at once, each write as one batch with an undo notice;
/// deleting a board, clearing one or deleting BulkDelete things or more in one call waits for the user, and is refused
/// when nobody can be asked.
internal sealed partial class BoardMcpPolicy
{
    public const string ListTool = "board_list";
    public const string ReadTool = "board_read";
    public const string AddTool = "board_add_items";
    public const string UpdateTool = "board_update_items";
    public const string DeleteTool = "board_delete_items";
    public const string ExportTool = "board_export_frame";
    public const string LabListTool = "lab_list";
    public const string LabAddTool = "board_add_lab_results";
    public const string UiTool = "board_ui";
    public const string UiLibraryTool = "board_ui_library";
    public const string UiEventsTool = "board_ui_events";

    /// This many deletions in one call, or more, need the user's yes.
    public const int BulkDelete = 5;

    /// How long board_ui_events waits for a message when none is queued, by default and at most. Codex gives one MCP
    /// tool call 60 s unless the server's tool_timeout_sec says otherwise; Claude Code gives a stdio server's call far
    /// longer (MCP_TOOL_TIMEOUT). The ceiling stays clear of the shorter one, with room for the relay and the reply.
    public const double DefaultUiWaitSeconds = 25;
    public const double MaxUiWaitSeconds = 50;

    /// The largest image an agent may have copied into a board (the board's own embed limit).
    public const long MaxAssetBytes = 200L * 1024 * 1024;

    public const int MaxItemsPerCall = 500;
    public const int MaxWebImagesPerCall = 20;
    public static readonly TimeSpan DeleteWindow = TimeSpan.FromMinutes(10);

    /// What board_add_items can make.
    public static readonly string[] Kinds = ["markdown", "sticky", "image", "palette", "frame", "stamp", "link"];

    private static readonly string[] Tools = [ListTool, ReadTool, AddTool, UpdateTool, DeleteTool, ExportTool, LabListTool, LabAddTool, UiTool, UiLibraryTool, UiEventsTool];
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".svg" };
    private const string BatchPrefix = "mcp-";

    private readonly IBoardMcpBackend backend;
    private readonly object deleteGate;
    private readonly Dictionary<string, List<(DateTimeOffset At, int Count)>> recentDeletes;
    private readonly Func<DateTimeOffset> utcNow;

    public BoardMcpPolicy(IBoardMcpBackend backend, Func<DateTimeOffset>? utcNow = null)
        : this(backend, utcNow ?? (() => DateTimeOffset.UtcNow), new object(), new Dictionary<string, List<(DateTimeOffset, int)>>(StringComparer.Ordinal))
    {
    }

    private BoardMcpPolicy(IBoardMcpBackend backend, Func<DateTimeOffset> utcNow, object deleteGate, Dictionary<string, List<(DateTimeOffset At, int Count)>> recentDeletes)
    {
        this.backend = backend;
        this.utcNow = utcNow;
        this.deleteGate = deleteGate;
        this.recentDeletes = recentDeletes;
    }

    /// When set, every tool reaches this board only: board_list shows it alone, a call naming another board is refused,
    /// and deleting the board is refused outright. A board AI run gets one of its own (ScopedTo), so what a guest wrote on
    /// a shared board can never steer the run into the user's other boards.
    public string? ScopedBoardId { get; init; }

    /// Asks the user about a destructive delete. With none registered the answer is no.
    public Func<BoardDeleteAsk, CancellationToken, Task<bool>>? ApproveDestructive { get; set; }

    /// Whether `boardId` is currently shared externally (when true, attaching local image files asks the user).
    public Func<string, bool>? IsSharedBoard { get; set; }

    /// Asks the user before copying local files onto a shared board. With none registered the answer is no.
    public Func<string, IReadOnlyList<string>, CancellationToken, Task<bool>>? ApproveLocalAssets { get; set; }

    /// Told after every write, for the undo notice. Called on a background thread.
    public Action<BoardUndoNotice>? OnBatchApplied { get; set; }

    /// Told what each board_ui call did (board id, the call as checked, its result, errors included), so the board AI's
    /// drafts can close the one the call was written from (BoardAiCoordinator.OnUiCall). Called on a background thread.
    public Action<string, BoardMcpUiCall, BoardMcpUiResult>? OnUiCall { get; set; }

    public static bool IsTool(string name) => Array.IndexOf(Tools, name) >= 0;

    public static bool IsDestructiveDelete(int itemCount, bool deleteBoard, bool clearAll) => deleteBoard || clearAll || itemCount >= BulkDelete;

    /// The same rules, the same approvers and the same delete window, for `boardId` alone (ScopedBoardId).
    public BoardMcpPolicy ScopedTo(string boardId) => new(backend, utcNow, deleteGate, recentDeletes)
    {
        ScopedBoardId = Id(boardId, "boardId"),
        ApproveDestructive = ApproveDestructive,
        IsSharedBoard = IsSharedBoard,
        ApproveLocalAssets = ApproveLocalAssets,
        OnBatchApplied = OnBatchApplied,
        OnUiCall = OnUiCall,
    };

    public async Task<IReadOnlyList<BoardMcpSummary>> List(CancellationToken ct)
    {
        var all = await backend.ListAsync(ct).ConfigureAwait(false);
        return ScopedBoardId is { } only ? all.Where(b => string.Equals(b.Id, only, StringComparison.Ordinal)).ToList() : all;
    }

    public async Task<BoardMcpSnapshot> Read(string? boardId, CancellationToken ct)
    {
        var board = await Existing(Board(boardId), ct).ConfigureAwait(false);
        // a file pin's name only, whatever the backend put there
        return board with { Items = board.Items.Select(i => i.FileName is null ? i : i with { FileName = Path.GetFileName(i.FileName) }).ToList() };
    }

    public async Task<BoardMcpWrite> Add(string? boardId, string? batchId, IReadOnlyList<BoardMcpNewItem> items, CancellationToken ct)
    {
        string board = Board(boardId), batch = Batch(batchId);
        if (items.Count == 0) throw new BoardMcpException("items is empty.");
        if (items.Count > MaxItemsPerCall) throw new BoardMcpException($"Too many items in one call (limit {MaxItemsPerCall}).");
        if (items.Count(i => i.ImageUrl is not null) > MaxWebImagesPerCall)
            throw new BoardMcpException($"Too many imageUrl downloads in one call (limit {MaxWebImagesPerCall}).");
        var checkedItems = items.Select(Checked).ToList(); // all of them, before the board changes at all
        await Existing(board, ct).ConfigureAwait(false);
        var localAssets = checkedItems.Where(i => i.AssetPath is not null).Select(i => i.AssetPath!).ToList();
        if (localAssets.Count > 0 && IsSharedBoard?.Invoke(board) == true)
        {
            if (ApproveLocalAssets is not { } approveAssets || !await approveAssets(board, localAssets, ct).ConfigureAwait(false))
                throw new BoardMcpException("Not added: attaching local images to a shared board needs the user's approval.");
            ct.ThrowIfCancellationRequested();
        }
        var ids = await backend.AddItemsAsync(board, batch, checkedItems, ct).ConfigureAwait(false);
        return Applied(board, batch, ids, ids.Count, Tr($"AI가 항목 {ids.Count}개를 추가했습니다", $"AI added {ids.Count} items"));
    }

    public async Task<BoardMcpWrite> Update(string? boardId, string? batchId, IReadOnlyList<BoardMcpUpdate> updates, CancellationToken ct)
    {
        string board = Board(boardId), batch = Batch(batchId);
        if (updates.Count == 0) throw new BoardMcpException("updates is empty.");
        if (updates.Count > MaxItemsPerCall) throw new BoardMcpException($"Too many updates in one call (limit {MaxItemsPerCall}).");
        foreach (var u in updates)
        {
            if (string.IsNullOrWhiteSpace(u.Id)) throw new BoardMcpException("Every update needs the id of what it changes.");
            CheckPlace(u.X, u.Y, u.W, u.H);
            if (u is { X: null, Y: null, W: null, H: null, FrameId: null, Title: null, Text: null, Markdown: null })
                throw new BoardMcpException("An update changes nothing: " + u.Id);
        }
        await Existing(board, ct).ConfigureAwait(false);
        var ids = await backend.UpdateItemsAsync(board, batch, updates, ct).ConfigureAwait(false);
        return Applied(board, batch, ids, ids.Count, Tr($"AI가 항목 {ids.Count}개를 수정했습니다", $"AI changed {ids.Count} items"));
    }

    public async Task<BoardMcpWrite> Delete(string? boardId, string? batchId, IReadOnlyList<string> itemIds, bool deleteBoard, bool clearAll, CancellationToken ct)
    {
        string board = Board(boardId), batch = Batch(batchId);
        if (deleteBoard && ScopedBoardId is not null) throw new BoardMcpException("Not deleted: the board AI cannot delete the board it works on.");
        var ids = itemIds.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Any(string.IsNullOrWhiteSpace)) throw new BoardMcpException("itemIds holds an empty id.");
        if (!deleteBoard && !clearAll && ids.Count == 0) throw new BoardMcpException("Nothing to delete: give itemIds, clearAll or deleteBoard.");
        var snapshot = await Existing(board, ct).ConfigureAwait(false);
        var all = deleteBoard || clearAll ? Everything(snapshot) : null;
        DateTimeOffset now = utcNow();
        int recent = deleteBoard || clearAll ? 0 : RecentDeleteCount(board, now);
        bool destructive = IsDestructiveDelete(ids.Count, deleteBoard, clearAll) || (recent + ids.Count >= BulkDelete);

        if (destructive)
        {
            if (ApproveDestructive is not { } approve)
                throw new BoardMcpException("Not deleted: this needs the user's approval, and Bloom cannot ask for it right now.");
            int totalDeleting = recent + ids.Count;
            string reason = deleteBoard ? Tr($"AI가 보드 ‘{snapshot.Title}’ 전체를 삭제하려고 합니다", $"AI wants to delete the board “{snapshot.Title}”")
                : clearAll ? Tr($"AI가 보드 ‘{snapshot.Title}’의 내용을 모두 지우려고 합니다", $"AI wants to clear everything on the board “{snapshot.Title}”")
                : ItemsReason(snapshot, ids.Count, totalDeleting);
            if (!await approve(new BoardDeleteAsk(board, all ?? ids, deleteBoard, reason), ct).ConfigureAwait(false))
                throw new BoardMcpException("Not deleted: the user did not allow it.");
            ct.ThrowIfCancellationRequested();
            ResetDeleteWindow(board);
        }

        if (deleteBoard)
        {
            await backend.DeleteBoardAsync(board, batch, ct).ConfigureAwait(false);
            return Applied(board, batch, [], all!.Count, Tr($"AI가 보드 ‘{snapshot.Title}’를 삭제했습니다", $"AI deleted the board “{snapshot.Title}”"));
        }
        var gone = clearAll
            ? await backend.ClearBoardAsync(board, batch, ct).ConfigureAwait(false)
            : await backend.DeleteItemsAsync(board, batch, ids, ct).ConfigureAwait(false);
        if (!destructive && gone.Count > 0) RecordDeletes(board, now, gone.Count);
        return Applied(board, batch, gone, gone.Count, Tr($"AI가 항목 {gone.Count}개를 삭제했습니다", $"AI deleted {gone.Count} items"));
    }

    /// The approval line for deleting `count` items in one call, `total` counting the recent ones.
    private static string ItemsReason(BoardMcpSnapshot snapshot, int count, int total) =>
        count >= BulkDelete
            ? Tr($"AI가 보드 ‘{snapshot.Title}’에서 항목 {count}개를 삭제하려고 합니다", $"AI wants to delete {count} items from the board “{snapshot.Title}”")
            : Tr($"AI가 보드 ‘{snapshot.Title}’에서 항목 {total}개를 연달아 삭제하려고 합니다", $"AI wants to delete {total} items in a row from the board “{snapshot.Title}”");

    private int RecentDeleteCount(string boardId, DateTimeOffset now)
    {
        lock (deleteGate)
        {
            if (!recentDeletes.TryGetValue(boardId, out var list)) return 0;
            list.RemoveAll(entry => now - entry.At > DeleteWindow);
            int total = 0;
            foreach (var entry in list) total += entry.Count;
            return total;
        }
    }

    private void RecordDeletes(string boardId, DateTimeOffset now, int count)
    {
        lock (deleteGate)
        {
            if (!recentDeletes.TryGetValue(boardId, out var list))
            {
                list = [];
                recentDeletes[boardId] = list;
            }
            list.RemoveAll(entry => now - entry.At > DeleteWindow);
            list.Add((now, count));
        }
    }

    private void ResetDeleteWindow(string boardId)
    {
        lock (deleteGate)
            recentDeletes.Remove(boardId);
    }

    public async Task<string> Export(string? boardId, string? frameId, CancellationToken ct)
    {
        string board = Board(boardId);
        string? frame = string.IsNullOrEmpty(frameId) ? null : Id(frameId, "frameId");
        var snapshot = await Existing(board, ct).ConfigureAwait(false);
        if (frame is not null && !snapshot.Frames.Any(f => f.Id == frame)) throw new BoardMcpException("No such frame: " + frame);
        return Path.GetFileName(await backend.ExportFrameAsync(board, frame, ct).ConfigureAwait(false)); // a name, never a path of this PC
    }

    /// lab_list: the finished lab sessions, their result files by name only.
    public async Task<IReadOnlyList<BoardMcpLabSession>> LabList(CancellationToken ct)
    {
        var all = await backend.ListLabAsync(ct).ConfigureAwait(false);
        return all.Select(s => s with { ResultFiles = s.ResultFiles.Select(Path.GetFileName).OfType<string>().ToList() }).ToList();
    }

    /// board_add_lab_results: a finished session's results as one batch. Copying them onto a shared board waits for the
    /// user, as local images do.
    public async Task<BoardMcpWrite> AddLabResults(string? boardId, string? batchId, string? sessionId, CancellationToken ct)
    {
        string board = Board(boardId), batch = Batch(batchId), session = Id(sessionId, "sessionId");
        await Existing(board, ct).ConfigureAwait(false);
        var found = (await backend.ListLabAsync(ct).ConfigureAwait(false)).FirstOrDefault(s => string.Equals(s.Id, session, StringComparison.Ordinal))
            ?? throw new BoardMcpException("No finished lab session with this id: " + session);
        if (IsSharedBoard?.Invoke(board) == true)
        {
            if (ApproveLocalAssets is not { } approveAssets || !await approveAssets(board, found.ResultFiles, ct).ConfigureAwait(false))
                throw new BoardMcpException("Not added: placing lab results on a shared board needs the user's approval.");
            ct.ThrowIfCancellationRequested();
        }
        var ids = await backend.AddLabResultsAsync(board, batch, session, ct).ConfigureAwait(false);
        int cards = Math.Max(0, ids.Count - 1); // the frame is not a card
        return Applied(board, batch, ids, ids.Count, Tr($"AI가 실험실 결과 카드 {cards}개를 놓았습니다", $"AI placed {cards} lab result cards"));
    }

    private async Task<BoardMcpSnapshot> Existing(string boardId, CancellationToken ct) =>
        await backend.ReadAsync(boardId, ct).ConfigureAwait(false) ?? throw new BoardMcpException("No such board: " + boardId);

    private static List<string> Everything(BoardMcpSnapshot board) =>
        [.. board.Items.Select(i => i.Id), .. board.Frames.Select(f => f.Id), .. board.Links.Select(l => l.Id), .. board.Comments.Select(c => c.Id)];

    private BoardMcpWrite Applied(string boardId, string batch, IReadOnlyList<string> ids, int count, string summary)
    {
        Notify(boardId, batch, count, summary);
        return new BoardMcpWrite(batch, ids, count);
    }

    private void Notify(string boardId, string batch, int count, string summary)
    {
        try
        {
            OnBatchApplied?.Invoke(new BoardUndoNotice(boardId, batch, summary, count));
        }
        catch (Exception e)
        {
            Log.Error("board mcp notice", e); // the change is made: a notice that fails must not report it as failed
        }
    }

    /// The board a call names, checked as an id and, for a scoped policy, as its own board.
    private string Board(string? boardId)
    {
        string board = Id(boardId, "boardId");
        if (ScopedBoardId is { } only && !string.Equals(board, only, StringComparison.Ordinal))
            throw new BoardMcpException("This AI turn can only reach the board it was started on (" + only + ").");
        return board;
    }

    /// Board and frame ids become folder and file names: letters, digits, - and _ only.
    private static string Id(string? value, string name) =>
        value is { Length: > 0 and <= 128 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? value
            : throw new BoardMcpException(name + " is missing or not an id.");

    /// The call's undo batch: a new one, or the agent's own name for it (calls sharing it undo together). The prefix
    /// keeps it apart from the batches made on screen.
    private static string Batch(string? asked)
    {
        if (string.IsNullOrEmpty(asked)) return BatchPrefix + Guid.NewGuid().ToString("N");
        string id = Id(asked, "batchId");
        return id.StartsWith(BatchPrefix, StringComparison.Ordinal) ? id : BatchPrefix + id;
    }

    private static BoardMcpNewItem Checked(BoardMcpNewItem item)
    {
        if (Array.IndexOf(Kinds, item.Kind) < 0) throw new BoardMcpException($"Unknown kind: {item.Kind}. Use one of {string.Join(", ", Kinds)}.");
        CheckPlace(item.X, item.Y, item.W, item.H);
        if (item.AssetPath is not null && item.Kind is not ("image" or "stamp"))
            throw new BoardMcpException("Only an image or a stamp takes assetPath.");
        if (item.ImageUrl is not null && item.Kind != "image")
            throw new BoardMcpException("Only an image item takes imageUrl.");
        if (item.AssetPath is not null && item.ImageUrl is not null)
            throw new BoardMcpException("Give either assetPath or imageUrl, not both.");
        if (item.SourceUrl is not null && item.Kind is not ("markdown" or "image" or "palette" or "sticky" or "frame"))
            throw new BoardMcpException("Only cards or frames take sourceUrl.");
        string? missing = item.Kind switch
        {
            "markdown" when item.Markdown is null && item.Text is null => "markdown",
            "sticky" when item.Text is null => "text",
            "image" when item.AssetPath is null && item.ImageUrl is null => "assetPath or imageUrl",
            "palette" when item.Palette is not { Count: > 0 } => "palette",
            "stamp" when string.IsNullOrEmpty(item.Stamp) && item.AssetPath is null => "stamp or assetPath",
            "link" when string.IsNullOrEmpty(item.FromId) || string.IsNullOrEmpty(item.ToId) => "fromId and toId",
            _ => null,
        };
        if (missing is not null) throw new BoardMcpException($"A {item.Kind} needs {missing}.");
        if (item.Kind == "markdown" && item.Markdown is null) item = item with { Markdown = item.Text, Text = null };
        if (item.AssetPath is not null) item = item with { AssetPath = Asset(item.AssetPath) };
        if (item.ImageUrl is not null) item = item with { ImageUrl = BoardWebImageFetcher.ValidateImageUrl(item.ImageUrl).AbsoluteUri };
        if (item.SourceUrl is not null) item = item with { SourceUrl = BoardWebImageFetcher.ValidateSourceUrl(item.SourceUrl) };
        return item;
    }

    private static void CheckPlace(double? x, double? y, double? w, double? h)
    {
        if (new[] { x, y, w, h }.Any(v => v is { } n && !double.IsFinite(n))) throw new BoardMcpException("x, y, w and h must be finite numbers.");
        if (w is <= 0 || h is <= 0) throw new BoardMcpException("w and h must be above 0.");
    }

    /// An image file on this PC's drives (no symlinks/junctions, magic-byte checked, no larger than MaxAssetBytes).
    private static string Asset(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Contains('\0')) throw new BoardMcpException("assetPath must be a full path: " + path);
        string full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\", StringComparison.Ordinal)) throw new BoardMcpException("assetPath cannot be a network or device path: " + path);
        if (full.AsSpan(2).Contains(':') || !Images.Contains(Path.GetExtension(full)))
            throw new BoardMcpException("assetPath must be an image file (" + string.Join(", ", Images) + "): " + path);
        var file = new FileInfo(full);
        if (!file.Exists) throw new BoardMcpException("No such file: " + path);
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new BoardMcpException("assetPath cannot be a symbolic link or junction: " + path);
        for (var dir = file.Directory; dir is not null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new BoardMcpException("assetPath cannot traverse a symbolic link or junction: " + path);
        if (File.ResolveLinkTarget(full, returnFinalTarget: true) is { } target && target.FullName.StartsWith(@"\\", StringComparison.Ordinal))
            throw new BoardMcpException("assetPath resolves to a network path: " + path);
        if (file.Length > MaxAssetBytes) throw new BoardMcpException("The file is larger than 200 MB: " + path);
        VerifyLocalImageMagic(full, file.Extension);
        return full;
    }

    private static void VerifyLocalImageMagic(string fullPath, string extension)
    {
        Span<byte> buf = stackalloc byte[512];
        int read;
        try
        {
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            read = stream.Read(buf);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new BoardMcpException("Could not open image asset: " + Path.GetFileName(fullPath));
        }
        ReadOnlySpan<byte> head = buf[..read];
        string ext = extension.ToLowerInvariant();
        bool ok = ext switch
        {
            ".png" => BoardWebImageFetcher.SniffImageExtension(head) == ".png",
            ".jpg" or ".jpeg" => BoardWebImageFetcher.SniffImageExtension(head) == ".jpg",
            ".gif" => BoardWebImageFetcher.SniffImageExtension(head) == ".gif",
            ".webp" => BoardWebImageFetcher.SniffImageExtension(head) == ".webp",
            ".bmp" => head.Length >= 2 && head[0] == (byte)'B' && head[1] == (byte)'M',
            ".tif" or ".tiff" => head.Length >= 4 && ((head[0] == 0x49 && head[1] == 0x49 && head[2] == 0x2A && head[3] == 0x00)
                || (head[0] == 0x4D && head[1] == 0x4D && head[2] == 0x00 && head[3] == 0x2A)),
            ".svg" => IsSvgHeader(head),
            _ => false,
        };
        if (!ok) throw new BoardMcpException("assetPath file content does not match its image extension: " + Path.GetFileName(fullPath));
    }

    private static bool IsSvgHeader(ReadOnlySpan<byte> head)
    {
        string text = System.Text.Encoding.UTF8.GetString(head).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return text.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }
}
