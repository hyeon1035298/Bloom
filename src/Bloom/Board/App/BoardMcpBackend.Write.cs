using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Board.Mcp;
using Bloom.Core;

namespace Bloom.Board.App;

/// board_add_items and board_update_items: what an agent's entries become on the board.
internal sealed partial class BoardMcpBackend
{
    public const int MaxPaletteColors = 64;

    /// An image copied or downloaded into the board's assets before the batch is made.
    /// A picture in the board's assets, with its colour strip made before the board's lock is taken.
    private sealed record PreparedAsset(string Sha256, string Extension, int Width, int Height, List<string> Palette);

    /// Images are copied (assetPath) or downloaded (imageUrl) into the assets first, then every entry becomes one op of a
    /// single batch, or none does (an asset already copied stays: content-addressed, it is just unused).
    public async Task<IReadOnlyList<string>> AddItemsAsync(string boardId, string batchId, IReadOnlyList<BoardMcpNewItem> items, CancellationToken ct)
    {
        if (!Listed(boardId)) throw new BoardMcpException("No such board: " + boardId);
        foreach (var item in items) PreCheck(item);
        BoardSession source;
        try
        {
            source = manager.Open(boardId);
        }
        catch (KeyNotFoundException)
        {
            throw new BoardMcpException("No such board: " + boardId);
        }
        var assets = new PreparedAsset?[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            manager.CheckCurrent(source);
            if (items[i].AssetPath is { } path) assets[i] = await Task.Run(() => CopyLocal(source, path), ct).ConfigureAwait(false);
            else if (items[i].ImageUrl is { } url) assets[i] = await FetchAsync(source, url, ct).ConfigureAwait(false);
        }
        ct.ThrowIfCancellationRequested();
        var ids = new List<string>();
        Apply(boardId, batchId, session =>
        {
            ids.Clear();
            return AddOps(session, batchId, items, assets, ids);
        }, source);
        return ids;
    }

    /// What can be checked before any file is copied or downloaded.
    private static void PreCheck(BoardMcpNewItem item)
    {
        Clamp(item.Title, MaxTitle, "title");
        Clamp(item.Text, MaxText, "text");
        Clamp(item.Markdown, MaxText, "markdown");
        if (item.Palette is { } palette)
        {
            if (palette.Count > MaxPaletteColors) throw new BoardMcpException($"A palette has at most {MaxPaletteColors} colours.");
            foreach (string hex in palette) NormalizeHex(hex);
        }
        if (item.Kind == "stamp" && item.Stamp is { } stamp && !(stamp.Length is > 0 and <= 32 && stamp.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw new BoardMcpException("stamp is a stamp name: letters, digits, - and _.");
    }

    private static List<BoardOp> AddOps(BoardSession session, string batch, IReadOnlyList<BoardMcpNewItem> items, PreparedAsset?[] assets, List<string> ids)
    {
        var doc = session.Snapshot();
        var place = new BoardPlacement(doc);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var ops = new List<BoardOp>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var n = items[i];
            BoardFrame? frame = null;
            if (n.FrameId is { Length: > 0 } frameId)
                frame = doc.Frames.Find(f => f.Id == frameId) ?? throw new BoardMcpException("No such frame: " + frameId);
            var op = n.Kind switch
            {
                "frame" => FrameOp(session, batch, n, frame, place, now),
                "stamp" => StampOp(session, batch, n, assets[i], frame, place, now),
                "link" => LinkOp(session, batch, n, doc, now),
                _ => CardOp(session, batch, n, assets[i], frame, place, now),
            };
            ops.Add(op);
            ids.Add(op.TargetId);
        }
        return ops;
    }

    private static BoardOp FrameOp(BoardSession session, string batch, BoardMcpNewItem n, BoardFrame? parent, BoardPlacement place, long now)
    {
        if (parent is not null) throw new BoardMcpException("A frame cannot sit inside another frame.");
        double w = n.W ?? 960, h = n.H ?? 640;
        var (x, y) = place.Next(w, h, null);
        var frame = new BoardFrame { Id = BoardOpFactory.NewId(), Title = n.Title ?? "", X = n.X ?? x, Y = n.Y ?? y, W = w, H = h, CreatedAt = now };
        return WithField(session.Ops.UpsertFrame(frame, batch), SourceUrlField, n.SourceUrl);
    }

    private static BoardOp StampOp(BoardSession session, string batch, BoardMcpNewItem n, PreparedAsset? asset, BoardFrame? frame, BoardPlacement place, long now)
    {
        double w = n.W ?? 64, h = n.H ?? 64;
        var (x, y) = place.Next(w, h, frame);
        var stamp = new BoardStamp
        {
            Id = BoardOpFactory.NewId(),
            StampKind = asset is null ? n.Stamp : null,
            CustomAssetHash = asset?.Sha256,
            CustomAssetExtension = asset?.Extension,
            X = n.X ?? x,
            Y = n.Y ?? y,
            W = w,
            H = h,
            CreatedAt = now,
        };
        return session.Ops.UpsertStamp(stamp, batch);
    }

    private static BoardOp LinkOp(BoardSession session, string batch, BoardMcpNewItem n, BoardDoc doc, long now)
    {
        foreach (string end in new[] { n.FromId!, n.ToId! })
            if (KindOf(doc, end) is not (BoardEntityKind.Item or BoardEntityKind.Frame)) throw new BoardMcpException("No such card or frame to link: " + end);
        var link = new BoardLink { Id = BoardOpFactory.NewId(), FromId = n.FromId!, ToId = n.ToId!, Style = LinkStyle.DashedAiSource, CreatedAt = now };
        return session.Ops.UpsertLink(link, batch);
    }

    private static BoardOp CardOp(BoardSession session, string batch, BoardMcpNewItem n, PreparedAsset? asset, BoardFrame? frame, BoardPlacement place, long now)
    {
        BoardItem item;
        (double W, double H) size;
        if (n.Kind == "markdown")
        {
            item = BoardItem.Create(BoardItemKind.Markdown, now);
            item.Markdown!.Title = n.Title ?? "";
            item.Markdown.Text = n.Markdown ?? n.Text ?? "";
            size = (320, 240);
        }
        else if (n.Kind == "sticky")
        {
            item = BoardItem.Create(BoardItemKind.Sticky, now);
            item.Sticky!.Text = n.Text ?? "";
            size = (200, 200);
        }
        else if (n.Kind == "palette")
        {
            item = BoardItem.Create(BoardItemKind.ColorToken, now);
            var colors = n.Palette!.Select(NormalizeHex).ToList();
            item.ColorToken!.SourceMode = ColorSourceMode.Seed;
            item.ColorToken.SeedHex = colors[0];
            item.ColorToken.PaletteHex = colors;
            size = (320, 120);
        }
        else if (n.Kind == "image" && asset is not null)
        {
            item = BoardItem.Create(BoardItemKind.Image, now);
            item.Image!.AssetHash = asset.Sha256;
            item.Image.Extension = asset.Extension;
            item.Image.OriginalWidth = asset.Width;
            item.Image.OriginalHeight = asset.Height;
            item.Image.PaletteHex = asset.Palette;
            size = Fit(asset.Width, asset.Height, 480);
        }
        else throw new BoardMcpException("Unknown kind: " + n.Kind);
        item.W = n.W ?? size.W;
        item.H = n.H ?? size.H;
        var (x, y) = place.Next(item.W, item.H, frame);
        item.X = n.X ?? x;
        item.Y = n.Y ?? y;
        item.Z = place.NextZ();
        item.FrameId = frame?.Id;
        return WithField(session.Ops.UpsertItem(item, batch), SourceUrlField, n.SourceUrl);
    }

    /// The ops of one board_update_items entry: only what is given changes.
    private static List<BoardOp> UpdateOps(BoardSession session, BoardDoc doc, string batch, BoardMcpUpdate u)
    {
        var ops = new List<BoardOp>();
        var item = doc.Items.Find(i => i.Id == u.Id && i.DeletedAt is null);
        var frame = item is null ? doc.Frames.Find(f => f.Id == u.Id) : null;
        var stamp = item is null && frame is null ? doc.Stamps.Find(s => s.Id == u.Id) : null;
        if (item is null && frame is null && stamp is null) throw new BoardMcpException("No such item: " + u.Id);
        void Set<T>(string field, T value) => ops.Add(session.Ops.SetField(u.Id, field, value, batch));
        bool moves = u.X is not null || u.Y is not null || u.W is not null || u.H is not null;
        if (item is { Locked: true } && moves) throw new BoardMcpException("The card is pinned in place: " + u.Id);
        if (u.X is { } x) Set("x", x);
        if (u.Y is { } y) Set("y", y);
        if (u.W is { } w) Set("w", w);
        if (u.H is { } h) Set("h", h);
        if (item is null)
        {
            if (u.FrameId is not null) throw new BoardMcpException("Only cards go into frames: " + u.Id);
            if (u.Text is not null || u.Markdown is not null) throw new BoardMcpException("A frame or stamp has no text: " + u.Id);
            if (u.Title is not null && frame is null) throw new BoardMcpException("A stamp has no title: " + u.Id);
            if (u.Title is not null) Set("title", Clamp(u.Title, MaxTitle, "title"));
            return ops;
        }
        if (u.FrameId is { } frameId)
        {
            if (frameId.Length > 0 && !doc.Frames.Exists(f => f.Id == frameId)) throw new BoardMcpException("No such frame: " + frameId);
            Set<string?>("frameId", frameId.Length == 0 ? null : frameId);
        }
        bool writes = u.Title is not null || u.Text is not null || u.Markdown is not null;
        if (item.Kind == BoardItemKind.Markdown)
        {
            if (u.Title is not null) Set("markdown.title", Clamp(u.Title, MaxTitle, "title"));
            if ((u.Markdown ?? u.Text) is { } text) Set("markdown.text", Clamp(text, MaxText, "markdown"));
        }
        else if (item.Kind == BoardItemKind.Sticky)
        {
            if (u.Title is not null) throw new BoardMcpException("A sticky has no title: " + u.Id);
            if ((u.Text ?? u.Markdown) is { } text) Set("sticky.text", Clamp(text, MaxText, "text"));
        }
        else if (writes) throw new BoardMcpException($"The text of a {KindName(item.Kind)} card cannot be changed: " + u.Id);
        return ops;
    }

    private static PreparedAsset CopyLocal(BoardSession source, string path)
    {
        string dir = source.Dir;
        string extension = BoardAssets.NormalizeExtension(Path.GetExtension(path));
        string sha;
        try
        {
            sha = BoardAssets.CopyIn(dir, path, extension, out _, BoardMcpPolicy.MaxAssetBytes, source);
        }
        catch (ObjectDisposedException)
        {
            throw new BoardMcpException("The board was closed.");
        }
        catch (BoardFileTooLargeException)
        {
            throw new BoardMcpException("The file is larger than 200 MB: " + Path.GetFileName(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new BoardMcpException("Could not read the image: " + Path.GetFileName(path));
        }
        string file = BoardAssets.AssetPath(dir, sha, extension);
        var (w, h) = Dimensions(file);
        return new PreparedAsset(sha, extension, w, h, BoardImagePalette.Of(file));
    }

    private async Task<PreparedAsset> FetchAsync(BoardSession source, string url, CancellationToken ct)
    {
        var (bytes, sniffed) = await download(url, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        manager.CheckCurrent(source);
        string dir = source.Dir;
        if (BoardWebImageFetcher.SniffImageExtension(bytes) is not { } ext || !string.Equals(ext, sniffed, StringComparison.Ordinal))
            throw new BoardMcpException("imageUrl did not return a PNG, JPEG, GIF or WebP image.");
        BoardWebImageFetcher.TryReadSafeDimensions(bytes, ext, out int w, out int h);
        string extension = BoardAssets.NormalizeExtension(ext);
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string file = BoardAssets.AssetPath(dir, sha, extension);
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(BoardAssets.AssetsDir(dir));
            AtomicFile.WriteBytes(file, bytes, durable: false);
        }
        return new PreparedAsset(sha, extension, w, h, BoardImagePalette.Of(file));
    }

    /// The pixel size from the file's header (PNG, JPEG, GIF, WebP); 0 × 0 for other formats.
    private static (int W, int H) Dimensions(string file)
    {
        var head = new byte[(int)Math.Min(new FileInfo(file).Length, 1 << 20)];
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            stream.ReadExactly(head);
        return BoardWebImageFetcher.SniffImageExtension(head) is { } ext && BoardWebImageFetcher.TryReadSafeDimensions(head, ext, out int w, out int h) ? (w, h) : (0, 0);
    }

    /// The card size for an image: its aspect, the longer side `max`.
    private static (double W, double H) Fit(int width, int height, double max)
    {
        if (width <= 0 || height <= 0) return (320, 240);
        double scale = Math.Min(1, max / Math.Max(width, height));
        return (Math.Max(16, width * scale), Math.Max(16, height * scale));
    }

    /// "#RGB", "#RRGGBB" (the # optional) as "#RRGGBB"; anything else is refused.
    internal static string NormalizeHex(string? text)
    {
        string hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
        if (hex.Length != 6 || !hex.All(char.IsAsciiHexDigit)) throw new BoardMcpException("Not a colour: " + text);
        return "#" + hex.ToUpperInvariant();
    }
}
