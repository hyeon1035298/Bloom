using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Board.App;

/// What the board MCP reaches (IBoardMcpBackend over BoardManager): the listed boards and nothing else of the PC. The
/// policy has checked each call; every write here is one MCP batch (BoardManager.ApplyAiBatch) made from the board as it
/// stands, all of it or none. What an agent reads has no local path: a file pin shows its name only.
internal sealed partial class BoardMcpBackend : IBoardMcpBackend
{
    /// Where board_export_frame's PNGs go, inside the board's folder (never packaged or shared).
    public const string ExportsFolder = "exports";

    /// The field a card or frame keeps its source citation in (kept by the reducer as a field of its own, shared).
    public const string SourceUrlField = "sourceUrl";

    public const int MaxTitle = 300;
    public const int MaxText = 100_000;

    private readonly BoardManager manager;
    private readonly BoardImageDownloader download;

    public BoardMcpBackend(BoardManager manager, BoardImageDownloader? download = null, BoardFrameExporter? exporter = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
        this.download = download ?? BoardWebImageFetcher.DownloadAsync;
        FrameExporter = exporter;
    }

    /// board_export_frame's renderer (the WPF board plugs one in, also after the manager is made); null: not available.
    public BoardFrameExporter? FrameExporter { get; set; }

    public Task<IReadOnlyList<BoardMcpSummary>> ListAsync(CancellationToken ct)
    {
        var open = manager.OpenBoardIds.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<BoardMcpSummary> list = manager.List()
            .Select(e => new BoardMcpSummary(e.Id, e.Title, FromMs(e.UpdatedAt), e.ItemCount, open.Contains(e.Id)))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<BoardMcpSnapshot?> ReadAsync(string boardId, CancellationToken ct)
    {
        if (!Listed(boardId)) return Task.FromResult<BoardMcpSnapshot?>(null);
        try
        {
            return Task.FromResult<BoardMcpSnapshot?>(ToSnapshot(manager.Snapshot(boardId)));
        }
        catch (Exception e) when (e is KeyNotFoundException or FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<BoardMcpSnapshot?>(null);
        }
    }

    public Task<IReadOnlyList<string>> UpdateItemsAsync(string boardId, string batchId, IReadOnlyList<BoardMcpUpdate> updates, CancellationToken ct)
    {
        var changed = new List<string>();
        Apply(boardId, batchId, session =>
        {
            changed.Clear();
            var doc = session.Snapshot();
            var ops = new List<BoardOp>();
            foreach (var u in updates)
            {
                ops.AddRange(UpdateOps(session, doc, batchId, u));
                if (!changed.Contains(u.Id, StringComparer.Ordinal)) changed.Add(u.Id);
            }
            return ops;
        });
        return Task.FromResult<IReadOnlyList<string>>(changed);
    }

    /// Exactly the listed ones go. A frame's cards stay on the board, taken out of the frame (frameId cleared).
    public Task<IReadOnlyList<string>> DeleteItemsAsync(string boardId, string batchId, IReadOnlyList<string> itemIds, CancellationToken ct)
    {
        var gone = new List<string>();
        Apply(boardId, batchId, session =>
        {
            gone.Clear();
            var doc = session.Snapshot();
            var listed = itemIds.ToHashSet(StringComparer.Ordinal);
            var ops = new List<BoardOp>();
            var detached = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in itemIds.Distinct(StringComparer.Ordinal))
            {
                if (KindOf(doc, id) is not { } kind) continue;
                ops.Add(session.Ops.Delete(kind, id, batchId));
                gone.Add(id);
                if (kind != BoardEntityKind.Frame) continue;
                foreach (var child in doc.Items)
                    if (child.DeletedAt is null && child.FrameId == id && !listed.Contains(child.Id) && detached.Add(child.Id))
                        ops.Add(session.Ops.SetField<string?>(child.Id, "frameId", null, batchId));
            }
            return ops;
        });
        return Task.FromResult<IReadOnlyList<string>>(gone);
    }

    /// Everything on the board goes (cards, frames, strokes, stamps, comments, links); the board itself stays.
    public Task<IReadOnlyList<string>> ClearBoardAsync(string boardId, string batchId, CancellationToken ct)
    {
        var gone = new List<string>();
        Apply(boardId, batchId, session =>
        {
            gone.Clear();
            var doc = session.Snapshot();
            var ops = new List<BoardOp>();
            void Add(BoardEntityKind kind, IEnumerable<string> ids)
            {
                foreach (string id in ids)
                {
                    ops.Add(session.Ops.Delete(kind, id, batchId));
                    gone.Add(id);
                }
            }
            Add(BoardEntityKind.Item, doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Id));
            Add(BoardEntityKind.Frame, doc.Frames.Select(f => f.Id));
            Add(BoardEntityKind.Stroke, doc.Strokes.Select(s => s.Id));
            Add(BoardEntityKind.Stamp, doc.Stamps.Select(s => s.Id));
            Add(BoardEntityKind.Comment, doc.Comments.Select(c => c.Id));
            Add(BoardEntityKind.Link, doc.Links.Select(l => l.Id));
            return ops;
        });
        return Task.FromResult<IReadOnlyList<string>>(gone);
    }

    public async Task DeleteBoardAsync(string boardId, string batchId, CancellationToken ct)
    {
        if (!await manager.DeleteBoardAsync(boardId).ConfigureAwait(false)) throw new BoardMcpException("No such board: " + boardId);
    }

    /// The renderer the WPF board plugs in draws it; without one the agent is told it needs the board window. Returns the
    /// PNG's file name only (it is in the board's exports folder): no path of this PC reaches the agent.
    public async Task<string> ExportFrameAsync(string boardId, string? frameId, CancellationToken ct)
    {
        if (FrameExporter is not { } exporter) throw new BoardMcpException("Exporting needs the board open in a Bloom window.");
        BoardDoc doc;
        string dir;
        try
        {
            doc = manager.Snapshot(boardId);
            dir = manager.BoardDir(boardId);
        }
        catch (KeyNotFoundException)
        {
            throw new BoardMcpException("No such board: " + boardId);
        }
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string output = Path.Combine(dir, ExportsFolder, (frameId ?? "board") + "-" + stamp + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        string written = await exporter(new BoardFrameExport(boardId, frameId, doc, dir, output), ct).ConfigureAwait(false);
        return Path.GetFileName(written);
    }

    /// The source citation an agent gave a card or frame (board_add_items' sourceUrl); null when there is none.
    public static string? SourceUrlOf(BoardDoc doc, string id)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return doc.Clocks.TryGetValue(id, out var clock) && clock?.Extra is { } extra && extra.TryGetValue(SourceUrlField, out var v)
            && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// The board as an agent sees it.
    internal static BoardMcpSnapshot ToSnapshot(BoardDoc doc)
    {
        var items = doc.Items.Where(i => i.DeletedAt is null).Select(i => ToItem(i, SourceUrlOf(doc, i.Id))).ToList();
        items.AddRange(doc.Stamps.Select(s => new BoardMcpItem(s.Id, "stamp", s.X, s.Y, s.W, s.H)
        {
            Text = s.StampKind,
            AssetHashes = s.CustomAssetHash is { } hash ? [hash] : null,
        }));
        return new BoardMcpSnapshot(doc.Meta.Id, doc.Meta.Title, FromMs(doc.Meta.UpdatedAt))
        {
            OverviewMarkdown = string.IsNullOrEmpty(doc.Meta.OverviewMarkdown) ? null : doc.Meta.OverviewMarkdown,
            Frames = doc.Frames.Select(f => new BoardMcpFrame(f.Id, f.Title, f.X, f.Y, f.W, f.H)).ToList(),
            Items = items,
            Links = doc.Links.Select(l => new BoardMcpLink(l.Id, l.FromId, l.ToId)).ToList(),
            Comments = doc.Comments.Select(c => new BoardMcpComment(c.Id, c.TargetItemId, c.Author, c.Text, c.Resolved)).ToList(),
        };
    }

    private static BoardMcpItem ToItem(BoardItem i, string? sourceUrl)
    {
        var dto = new BoardMcpItem(i.Id, KindName(i.Kind), i.X, i.Y, i.W, i.H) { FrameId = i.FrameId, SourceUrl = sourceUrl };
        return i.Kind switch
        {
            BoardItemKind.Markdown when i.Markdown is { } m => dto with { Title = m.Title, Markdown = m.Text },
            BoardItemKind.Sticky when i.Sticky is { } s => dto with { Text = s.Text },
            BoardItemKind.Image when i.Image is { } img => dto with { AssetHashes = [img.AssetHash], Palette = img.PaletteHex.Count > 0 ? img.PaletteHex : null },
            BoardItemKind.ColorToken when i.ColorToken is { } c => dto with { Palette = c.PaletteHex, Text = c.SeedHex },
            BoardItemKind.Compare when i.Compare is { } c => dto with { AssetHashes = [c.AssetHashA, c.AssetHashB] },
            BoardItemKind.Typo when i.Typo is { } t => dto with { Title = t.FontFamily, Text = t.SampleText, AssetHashes = t.AssetHash is { } h ? [h] : null },
            // the name only: never LocalPath, never a folder
            BoardItemKind.FilePin when i.FilePin is { } p => dto with
            {
                FileName = Path.GetFileName(p.FileName),
                AssetHashes = p.StorageMode == FilePinStorageMode.Embedded && p.Sha256 is { } sha ? [sha] : null,
            },
            BoardItemKind.AiTask when i.AiTask is { } a => dto with { Title = a.Status.ToString(), Text = a.Summary },
            // what the user filled in, readable by any agent on the board (the board is the trust boundary)
            BoardItemKind.Ui when i.Ui is { } u => LiveCard(dto, u),
            _ => dto,
        };
    }

    /// A live card as board_read shows it: its program, its state with the program's defaults under the stored values,
    /// and what goes wrong when it renders (none for a card that renders cleanly).
    private static BoardMcpItem LiveCard(BoardMcpItem dto, BoardUi ui)
    {
        var session = BoardUiPrograms.Open(ui);
        var errors = session.Errors.Select(e => e.ToJson()).ToList();
        return dto with
        {
            Title = ui.Title,
            SurfaceId = ui.SurfaceId,
            Program = ui.Program,
            State = JsonSerializer.SerializeToElement(BoardUiPrograms.StateOf(session)),
            Errors = errors.Count > 0 ? errors : null,
        };
    }

    /// The kind names an agent reads (the ones it can make are BoardMcpPolicy.Kinds).
    private static string KindName(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Markdown => "markdown",
        BoardItemKind.Sticky => "sticky",
        BoardItemKind.Image => "image",
        BoardItemKind.ColorToken => "palette",
        BoardItemKind.Compare => "compare",
        BoardItemKind.Typo => "typo",
        BoardItemKind.FilePin => "filePin",
        BoardItemKind.AiTask => "aiTask",
        BoardItemKind.Ui => "ui",
        _ => "unknown",
    };

    /// What a live id on the board is; null when nothing live has it.
    private static BoardEntityKind? KindOf(BoardDoc doc, string id) =>
        doc.Items.Exists(i => i.Id == id && i.DeletedAt is null) ? BoardEntityKind.Item
        : doc.Frames.Exists(f => f.Id == id) ? BoardEntityKind.Frame
        : doc.Stamps.Exists(s => s.Id == id) ? BoardEntityKind.Stamp
        : doc.Links.Exists(l => l.Id == id) ? BoardEntityKind.Link
        : doc.Comments.Exists(c => c.Id == id) ? BoardEntityKind.Comment
        : doc.Strokes.Exists(s => s.Id == id) ? BoardEntityKind.Stroke
        : null;

    private bool Listed(string boardId) => BoardStore.IsValidId(boardId) && manager.Store.Find(boardId) is not null;

    /// One MCP batch; a board that went away meanwhile is the agent's "no such board".
    private void Apply(string boardId, string batchId, Func<BoardSession, IReadOnlyList<BoardOp>> build, BoardSession? expected = null)
    {
        if (!Listed(boardId)) throw new BoardMcpException("No such board: " + boardId);
        try
        {
            manager.ApplyAiBatch(boardId, batchId, build, expected);
        }
        catch (KeyNotFoundException)
        {
            throw new BoardMcpException("No such board: " + boardId);
        }
    }

    private static DateTimeOffset FromMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(ms, 0, 253402300799999));

    /// An upsert op's entity with one more field (the source citation), which the reducer keeps as a field of its own.
    private static BoardOp WithField(BoardOp op, string name, string? value)
    {
        if (value is null || op.Value is not { ValueKind: JsonValueKind.Object } entity) return op;
        if (JsonNode.Parse(entity.GetRawText()) is not JsonObject node) return op;
        node[name] = value;
        return op with { Value = BoardJson.Parse(node.ToJsonString()) };
    }

    private static string Clamp(string? text, int max, string what)
    {
        text ??= "";
        if (text.Length > max) throw new BoardMcpException($"{what} is longer than {max} characters.");
        return text;
    }
}
