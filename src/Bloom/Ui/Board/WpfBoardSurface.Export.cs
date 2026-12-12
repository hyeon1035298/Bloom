using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// board_export_frame's renderer: a frame (or the whole board) drawn offscreen with the same painters at 2× and written
/// as a PNG. Callable from any thread; the drawing runs on the surface's dispatcher, the decoding and the file write off it.
internal sealed partial class WpfBoardSurface
{
    /// Pixels per board unit when the result stays within MaxExportPixels.
    private const double ExportScale = 2.0;

    /// The longest side of an exported PNG.
    private const int MaxExportPixels = 4096;

    /// Room around what is exported, in board units.
    private const double ExportPadding = 24;

    public Task<string> ExportFrameAsync(BoardFrameExport request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Dispatcher.CheckAccess())
            return Dispatcher.InvokeAsync(() => ExportOnUiAsync(request, ct), DispatcherPriority.Normal, ct).Task.Unwrap();
        return ExportOnUiAsync(request, ct);
    }

    private async Task<string> ExportOnUiAsync(BoardFrameExport request, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ct.ThrowIfCancellationRequested();
        BoardDoc doc = request.Doc;
        BoardFrame? frame = null;
        if (request.FrameId is { } frameId)
            frame = doc.Frames.Find(f => f.Id == frameId) ?? throw new BoardMcpException("No frame with this id on the board: " + frameId);
        Rect bounds = frame is not null ? FrameRect(frame) : BoardUiState.ComputeContentBounds(doc);
        // a card's place or size that is not a number (a guest's edit) leaves nothing to measure
        if (bounds.IsEmpty || !double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) || !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
            bounds = new Rect(0, 0, 800, 600);
        bounds = new Rect(bounds.X - ExportPadding, bounds.Y - ExportPadding - (frame is not null ? 32 : 0), bounds.Width + (ExportPadding * 2), bounds.Height + (ExportPadding * 2) + (frame is not null ? 32 : 0));
        double scale = Math.Min(ExportScale, MaxExportPixels / Math.Max(bounds.Width, bounds.Height));
        // clamped before the cast: a number too large for an int must not wrap
        int pixelWidth = (int)Math.Clamp(Math.Ceiling(bounds.Width * scale), 1, MaxExportPixels);
        int pixelHeight = (int)Math.Clamp(Math.Ceiling(bounds.Height * scale), 1, MaxExportPixels);

        var items = new List<BoardItem>();
        foreach (var item in doc.Items)
            if (item.DeletedAt is null && bounds.IntersectsWith(ItemCullBounds(item))) items.Add(item);
        items.Sort(CompareByZ);

        // the pictures first, decoded off the UI thread at the size they are drawn at
        string boardDir = request.BoardDir;
        var pictures = PicturesOf(items, doc, bounds, scale);
        await Task.Run(() =>
        {
            foreach (var (hash, extension, width) in pictures)
            {
                ct.ThrowIfCancellationRequested();
                lodCache.GetImageNow(boardDir, hash, extension, width);
            }
        }, ct);
        ct.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed, this);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            DrawExport(dc, doc, boardDir, bounds, scale, items, frame);
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        string output = request.OutputPath;
        await Task.Run(() => WritePng(bitmap, output), ct);
        return output;
    }

    /// 이미지로 저장: one image card gives its picture file as it was added (its format and pixels); any other card, or
    /// several, is drawn as board_export_frame draws (2×, ground, with the connectors between them and the markup on
    /// them) into a PNG. The user names the file; a notice says how it went.
    private async Task SaveCardsImageAsync(IReadOnlyList<string> ids)
    {
        var doc = state.Doc;
        var chosen = new HashSet<string>(ids, StringComparer.Ordinal);
        var cards = doc.Items.Where(i => i.DeletedAt is null && chosen.Contains(i.Id)).ToList();
        if (cards.Count == 0) return;
        string boardDir = state.BoardDir;
        string? original = cards is [{ Kind: BoardItemKind.Image, Image: { } image }] ? BoardHostBridge.FindAsset(boardDir, image.AssetHash) : null;
        string extension = original is null ? "png" : Path.GetExtension(original).TrimStart('.').ToLowerInvariant();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = SuggestedName(cards[0]),
            DefaultExt = "." + extension,
            AddExtension = true,
            OverwritePrompt = true,
            Filter = $"{extension.ToUpperInvariant()} (*.{extension})|*.{extension}",
        };
        bool? picked = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (picked != true) return;
        string target = dialog.FileName;
        try
        {
            if (original is not null) await Task.Run(() => File.Copy(original, target, overwrite: true));
            else await ExportFrameAsync(new BoardFrameExport(state.BoardId, null, OnlyCards(doc, chosen), boardDir, target), CancellationToken.None);
            state.PostNotice(new BoardNotice("save", G.Download, Tr("이미지로 저장했습니다", "Saved as image"), Path.GetFileName(target), [], SavedNoticeStay));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException or System.Security.SecurityException)
        {
            Log.Error("board save image", e);
            state.PostNotice(new BoardNotice("save", G.Warning, Tr("이미지로 저장하지 못했습니다", "Couldn't save image"), Tr("다른 위치에 다시 저장하세요.", "Try saving to another location."), [], SavedNoticeStay));
        }
    }

    private static readonly TimeSpan SavedNoticeStay = TimeSpan.FromSeconds(4);

    /// A file name from the card: its caption or title, else the kind's word; no character Windows refuses in a name.
    private static string SuggestedName(BoardItem card)
    {
        string name = card.Image?.Caption ?? card.Markdown?.Title ?? "";
        if (string.IsNullOrWhiteSpace(name)) name = Tr("보드 카드", "Board card");
        foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, ' ');
        name = name.Trim();
        return name.Length > 60 ? name[..60].TrimEnd() : name;
    }

    /// The board with only the chosen cards on it, the connectors between two of them and the markup on them.
    private static BoardDoc OnlyCards(BoardDoc doc, HashSet<string> ids) => new()
    {
        Meta = doc.Meta,
        Items = doc.Items.Where(i => ids.Contains(i.Id)).ToList(),
        Links = doc.Links.Where(l => ids.Contains(l.FromId) && ids.Contains(l.ToId)).ToList(),
        Strokes = doc.Strokes.Where(s => s.AttachedToItemId is { } on && ids.Contains(on)).ToList(),
        Stamps = doc.Stamps.Where(s => s.AttachedToItemId is { } on && ids.Contains(on)).ToList(),
        Comments = doc.Comments.Where(c => c.TargetItemId is { } on && ids.Contains(on)).ToList(),
        Clocks = doc.Clocks,
    };

    /// Everything inside `bounds`, in board units moved to the origin: ground, frames (only `frame` when one is asked
    /// for), cards by Z, links, markup. Nothing selected or hovered.
    private void DrawExport(DrawingContext dc, BoardDoc doc, string boardDir, Rect bounds, double scale, List<BoardItem> items, BoardFrame? frame)
    {
        var images = new ExportImages(lodCache);
        dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
        dc.PushClip(new RectangleGeometry(bounds));
        dc.DrawRectangle(ink.Ground, null, bounds);
        foreach (var f in doc.Frames)
        {
            if (frame is not null ? f.Id != frame.Id : !bounds.IntersectsWith(FrameCullBounds(f))) continue;
            try
            {
                markupPainter.DrawFrame(dc, f, doc, false, colors);
            }
            catch (Exception e)
            {
                PaintFailed(f.Id, e);
            }
        }
        foreach (var item in items)
        {
            try
            {
                cardPainter.DrawCard(dc, item, doc, boardDir, images, scale, false, false, false, colors, static () => { });
                DrawUiPicture(dc, item, scale, 1 / scale, always: true); // a live card exports as its picture
            }
            catch (Exception e)
            {
                PaintFailed(item.Id, e);
            }
        }
        var live = new Dictionary<string, BoardItem>(StringComparer.Ordinal);
        foreach (var item in doc.Items)
            if (item.DeletedAt is null) live[item.Id] = item;
        foreach (var link in doc.Links)
        {
            if (!live.TryGetValue(link.FromId, out var from) || !live.TryGetValue(link.ToId, out var to)) continue;
            Rect span = ItemBounds(from);
            span.Union(ItemBounds(to));
            if (!bounds.IntersectsWith(span)) continue;
            try
            {
                markupPainter.DrawLink(dc, link, doc, colors);
            }
            catch (Exception e)
            {
                PaintFailed(link.Id, e);
            }
        }
        DrawMarkup(dc, doc, boardDir, bounds, images, live: false);
        dc.Pop();
        dc.Pop();
    }

    /// The pictures the cards and stamps in the export draw: (hash, extension, width in pixels).
    private static List<(string Hash, string Extension, int Width)> PicturesOf(List<BoardItem> items, BoardDoc doc, Rect bounds, double scale)
    {
        var list = new List<(string, string, int)>();
        void Add(string? hash, string? extension, double width)
        {
            if (BoardAssets.IsSha256(hash)) list.Add((hash!, extension ?? "png", Math.Max(1, (int)Math.Ceiling(width * scale))));
        }
        foreach (var item in items)
        {
            if (item.Image is { } image) Add(image.AssetHash, image.Extension, item.W);
            if (item.Compare is { } compare)
            {
                Add(compare.AssetHashA, compare.ExtensionA, item.W);
                Add(compare.AssetHashB, compare.ExtensionB, item.W);
            }
        }
        foreach (var stamp in doc.Stamps)
            if (bounds.IntersectsWith(StampBounds(stamp))) Add(stamp.CustomAssetHash, stamp.CustomAssetExtension, stamp.W);
        return list;
    }

    /// Written beside the target first, then moved over it, so a half-written PNG is never what the agent is given.
    private static void WritePng(BitmapSource bitmap, string path)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string staging = full + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                encoder.Save(stream);
            File.Move(staging, full, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(staging)) File.Delete(staging);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // left as a .partial: nothing reads those
            }
            throw;
        }
    }

    /// The export cannot wait for a redraw: pictures come decoded now (most already are, from the warm-up above).
    private sealed class ExportImages(BoardLodCache cache) : IBoardImageProvider
    {
        public ImageSource? GetImage(string boardDir, string assetHash, string extension, int desiredPixelWidth, Action onDecoded) =>
            cache.GetImageNow(boardDir, assetHash, extension, desiredPixelWidth);
    }
}
