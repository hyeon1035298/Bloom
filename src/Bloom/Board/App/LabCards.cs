using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Board.Mcp;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Board.App;

/// A 디자인 실험실 session's results as board cards, by kind, laid out in one frame titled with the session:
/// Image to Prompt: the prompt (one line and its layers) as a Markdown card, its pictures (grid.png, drawings) as image
/// cards. Extract Taste: each piece of the canvas as the gate shot it (an image card at the canvas's own size, titled
/// with the piece's name), a colour token card per colour of the summary, the summary (feel, fonts, rules) as a
/// Markdown card and the canvas (index.html) as a file pin. Device Frames: each saved PNG as an image card. Type QA: the
/// best round's measured picture as an image card and its summary.md as a file pin.
/// Files are copied into the board's assets (the lab folder stays the source); a missing file is skipped, and only files
/// inside the session's own folder are read. No board, window or manager here: the callers apply the ops.
internal static class LabCards
{
    public const double MinFrameWidth = 320;

    /// Between a bundle's cards: their titles sit inside them, so about half the taste canvas's gaps.
    private const double WallGap = 48;

    private const double ImageSide = 360, MarkdownW = 320, MarkdownH = 240, PinW = 260, PinH = 96, ColorW = 340, ColorH = 160;
    private const double UnknownImageW = 320, UnknownImageH = 240, MinImageSide = 48;
    private const int HeadBytes = 1 << 20;
    private const int MaxFreeSpotSteps = 200;

    /// The bundle frame's title: the session's title, else its kind's name.
    public static string Title(LabSession s) => s.Title.Trim() is { Length: > 0 } title ? title : s.Kind.Name();

    /// Whether a file of this name can be an input of `kind`, as the kind's start panel takes it.
    public static bool Takes(LabKind kind, string file) => kind switch
    {
        LabKind.ImagePrompt or LabKind.Frames => PictureFiles.IsPictureName(file),
        LabKind.Taste => TasteMedia.Kind(file) is not null,
        LabKind.TypeQa => PictureFiles.IsPictureName(file) || TypeQaFonts.IsFontName(file),
        _ => false,
    };

    /// The results a bundle of the session would take in now (without copying anything).
    public static IReadOnlyList<string> Keys(LabSession s) => Sources(s).Select(source => source.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// The session's results as cards, their files copied into `boardDir`'s assets; the results in `placed` left out.
    public static LabBundle Build(LabSession s, string boardDir, IReadOnlyCollection<string>? placed = null, long? nowUtcMs = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentException.ThrowIfNullOrEmpty(boardDir);
        long now = nowUtcMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var keys = new List<string>();
        var cards = new List<LabCard>();
        foreach (var (key, make) in Sources(s))
        {
            if (placed?.Contains(key, StringComparer.OrdinalIgnoreCase) == true) continue;
            if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase)) keys.Add(key);
            foreach (var item in make(boardDir, now)) cards.Add(new LabCard(key, item));
        }
        return new LabBundle(Title(s), cards, keys);
    }

    /// The bundle packed like the taste canvas (LabWall) inside a new frame (copies of its cards; the bundle is left as
    /// it is). The frame's top-left is (x, y) when given, else the first free place right of `beside` (going down past
    /// what is there), else the board's next free place (BoardPlacement); the cards stack above every card on the board.
    public static (BoardFrame Frame, List<BoardItem> Cards) Lay(LabBundle bundle, BoardDoc doc, double? x = null, double? y = null, BoardItem? beside = null, long? nowUtcMs = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentNullException.ThrowIfNull(doc);
        var cards = bundle.Cards.Select(c => BoardJson.Clone(c.Item)).ToList();
        var spots = LabWall.Pack(cards.Select(c => (c.W, c.H)).ToList(), WallGap, WallGap);
        double right = 0, bottom = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            (card.X, card.Y) = (BoardPlacement.Gap + spots[i].X, BoardPlacement.FrameHeader + spots[i].Y); // inside the frame for now
            right = Math.Max(right, card.X + card.W);
            bottom = Math.Max(bottom, card.Y + card.H);
        }
        double w = Math.Max(MinFrameWidth, right + BoardPlacement.Gap), h = Math.Max(BoardPlacement.FrameHeader, bottom) + BoardPlacement.Gap;
        var place = new BoardPlacement(doc);
        (double X, double Y) auto = x is not null && y is not null ? (0.0, 0.0)
            : beside is not null ? FreeSpot(doc, BoardPlacement.Beside(beside), w, h)
            : place.Next(w, h, null);
        var frame = new BoardFrame
        {
            Id = BoardOpFactory.NewId(),
            Title = bundle.Title,
            X = x ?? auto.X,
            Y = y ?? auto.Y,
            W = w,
            H = h,
            CreatedAt = nowUtcMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        foreach (var card in cards)
        {
            card.X += frame.X;
            card.Y += frame.Y;
            card.FrameId = frame.Id;
            card.Z = place.NextZ();
        }
        return (frame, cards);
    }

    /// The frame and its cards as the ops of one batch, the frame's first.
    public static List<BoardOp> Ops(BoardOpFactory ops, BoardFrame frame, IReadOnlyList<BoardItem> cards, string batchId)
    {
        ArgumentNullException.ThrowIfNull(ops);
        return [ops.UpsertFrame(frame, batchId), .. cards.Select(c => ops.UpsertItem(c, batchId))];
    }

    /// The first place at `from` or below it where a w × h box overlaps nothing on the board.
    public static (double X, double Y) FreeSpot(BoardDoc doc, (double X, double Y) from, double w, double h)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var boxes = doc.Items.Where(i => i.DeletedAt is null).Select(i => (i.X, i.Y, i.W, i.H))
            .Concat(doc.Frames.Select(f => (f.X, f.Y, f.W, f.H)))
            .Concat(doc.Stamps.Select(s => (s.X, s.Y, s.W, s.H)))
            .ToList();
        var (x, y) = from;
        for (int step = 0; step < MaxFreeSpotSteps; step++)
        {
            int hit = boxes.FindIndex(b => b.X < x + w && x < b.X + b.W && b.Y < y + h && y < b.Y + b.H);
            if (hit < 0) break;
            y = boxes[hit].Y + boxes[hit].H + BoardPlacement.Gap;
        }
        return (x, y);
    }

    /// What each kind makes, result by result: the result's key and what makes its cards.
    private static List<(string Key, Func<string, long, List<BoardItem>> Make)> Sources(LabSession s)
    {
        var sources = new List<(string, Func<string, long, List<BoardItem>>)>();
        switch (s.Kind)
        {
            case LabKind.ImagePrompt:
                foreach (var r in s.Results)
                {
                    if (Same(r.Path, ImagePromptDoc.RelativeFile)) sources.Add((r.Path, (_, now) => PromptCard(s, now)));
                    else
                    {
                        string? file = Inside(s, r.Path);
                        sources.Add((r.Path, (dir, now) => FileCard(dir, file, now)));
                    }
                }
                break;
            case LabKind.Taste:
                foreach (var piece in TastePieces.Read(s))
                {
                    string key = Relative(s, piece.Shot);
                    string? shot = Inside(s, key);
                    sources.Add((key, (dir, now) => PieceCard(dir, shot, piece.Name, now)));
                }
                var canvas = s.Results.Find(r => Same(r.Path, Relative(s, TasteFiles.Canvas(s))));
                var summary = s.Results.Find(r => Same(r.Path, Relative(s, TasteFiles.Summary(s)))) ?? canvas;
                if (summary is not null) sources.Add((summary.Path, (_, now) => TasteCards(s, now)));
                if (canvas is not null)
                {
                    string? file = Inside(s, canvas.Path);
                    sources.Add((canvas.Path, (dir, now) => PinCard(dir, file, now)));
                }
                break;
            case LabKind.Frames:
                foreach (var r in s.Results)
                {
                    string? file = Inside(s, r.Path);
                    sources.Add((r.Path, (dir, now) => FileCard(dir, file, now)));
                }
                break;
            case LabKind.TypeQa:
                if (BestRound(s) is { } best)
                {
                    string? report = Inside(s, best.Path), picture = best.Note is { } note ? Inside(s, note) : null;
                    string? summaryFile = report is null ? null : Path.Combine(Path.GetDirectoryName(report)!, TypeQaRun.SummaryFile);
                    sources.Add((best.Path, (dir, now) => [.. FileCard(dir, picture, now), .. PinCard(dir, summaryFile, now)]));
                }
                break;
        }
        return sources;
    }

    /// The Type QA round with the fewest 수정 among those whose report can be read; on a tie the earlier one.
    private static LabResult? BestRound(LabSession s)
    {
        LabResult? best = null;
        int bestFixes = int.MaxValue;
        foreach (var r in s.Results.Where(r => r.Name == "r" + r.Round.ToString("00", CultureInfo.InvariantCulture)).OrderBy(r => r.Round))
        {
            if (Inside(s, r.Path) is not { } report || Fixes(report) is not { } fixes || fixes >= bestFixes) continue;
            best = r;
            bestFixes = fixes;
        }
        return best;
    }

    /// The 수정 findings in a type-qa report.json; null when it can't be read.
    private static int? Fixes(string report)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(report));
            return doc.RootElement.GetProperty("findings").EnumerateArray()
                .Count(f => f.ValueKind == JsonValueKind.Object && f.TryGetProperty("verdict", out var v) && v.ValueKind == JsonValueKind.String && v.GetString() == TypeQaVerdicts.Fix);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Error("lab cards type-qa report", e);
            return null;
        }
    }

    /// Image to Prompt's prompt: the one line, then its layers back to front.
    private static List<BoardItem> PromptCard(LabSession s, long now)
    {
        ImagePromptDoc? doc;
        try
        {
            doc = ImagePromptDoc.Load(s);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("lab cards prompt", e);
            return [];
        }
        if (doc is null) return [];
        var text = new StringBuilder(doc.OneLine);
        var layers = doc.Layers.Where(l => l.Prompt.Length > 0).ToList();
        if (layers.Count > 0)
        {
            text.Append("\n\n## ").Append(Tr("레이어", "Layers")).Append('\n');
            foreach (var layer in layers) text.Append("- **").Append(layer.Name.Length > 0 ? layer.Name : layer.Id).Append("** ").Append(layer.Prompt).Append('\n');
        }
        return [Markdown(Tr("프롬프트", "Prompt"), text.ToString().TrimEnd(), now)];
    }

    /// Extract Taste's summary: a colour token card per colour, then the feel, fonts and rules as a Markdown card.
    private static List<BoardItem> TasteCards(LabSession s, long now)
    {
        var summary = TasteSummary.Saved(s);
        var cards = new List<BoardItem>();
        foreach (var color in summary.Colors)
        {
            var item = BoardItem.Create(BoardItemKind.ColorToken, now);
            string hex = color.Hex.ToUpperInvariant();
            item.ColorToken!.SourceMode = ColorSourceMode.Seed;
            item.ColorToken.SeedHex = hex;
            item.ColorToken.PaletteHex = [hex];
            (item.W, item.H) = (ColorW, ColorH);
            cards.Add(item);
        }
        var text = new StringBuilder();
        if (summary.Feels.Length > 0) text.Append(summary.Feels).Append("\n\n");
        if (summary.Fonts.Count > 0)
        {
            text.Append("## ").Append(Tr("글꼴", "Fonts")).Append('\n');
            foreach (var font in summary.Fonts)
            {
                text.Append("- **").Append(font.Family).Append("**");
                if (font.Weights.Count > 0) text.Append(' ').Append(string.Join(", ", font.Weights));
                if (font.Use.Length > 0) text.Append(' ').Append(font.Use);
                text.Append('\n');
            }
            text.Append('\n');
        }
        if (summary.Rules.Count > 0)
        {
            text.Append("## ").Append(Tr("규칙", "Rules")).Append('\n');
            foreach (string rule in summary.Rules) text.Append("- ").Append(rule).Append('\n');
            text.Append('\n');
        }
        if (summary.Avoid.Length > 0) text.Append("## ").Append(Tr("피할 것", "Avoid")).Append('\n').Append(summary.Avoid).Append('\n');
        if (text.Length > 0) cards.Add(Markdown(Tr("취향 요약", "Taste summary"), text.ToString().TrimEnd(), now));
        return cards;
    }

    private static BoardItem Markdown(string title, string text, long now)
    {
        var item = BoardItem.Create(BoardItemKind.Markdown, now);
        item.Markdown!.Title = title;
        item.Markdown.Text = text;
        (item.W, item.H) = (MarkdownW, MarkdownH);
        return item;
    }

    /// A picture (PNG, JPEG, GIF, WebP) as an image card, any other file as a file pin; nothing when it is not there.
    private static List<BoardItem> FileCard(string boardDir, string? file, long now)
    {
        if (!Readable(file)) return [];
        try
        {
            long length = new FileInfo(file!).Length;
            var head = new byte[(int)Math.Min(length, HeadBytes)];
            using (var stream = new FileStream(file!, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                stream.ReadExactly(head);
            if (length > BoardAssets.EmbedHardMaxBytes || BoardWebImageFetcher.SniffImageExtension(head) is not { } sniffed) return PinCard(boardDir, file, now);
            string extension = BoardAssets.NormalizeExtension(sniffed);
            string sha = BoardAssets.CopyIn(boardDir, file!, extension, out _);
            BoardWebImageFetcher.TryReadSafeDimensions(head, sniffed, out int w, out int h);
            var item = BoardItem.Create(BoardItemKind.Image, now);
            item.Image!.AssetHash = sha;
            item.Image.Extension = extension;
            item.Image.OriginalWidth = w;
            item.Image.OriginalHeight = h;
            item.Image.PaletteHex = BoardImagePalette.Of(BoardAssets.AssetPath(boardDir, sha, extension));
            (item.W, item.H) = Fit(w, h);
            return [item];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab cards " + Path.GetFileName(file), e);
            return [];
        }
    }

    /// A taste piece's shot as an image card at the canvas's own size (the shot is TasteChecker.ItemScale times it),
    /// titled with the piece's name.
    private static List<BoardItem> PieceCard(string boardDir, string? shot, string name, long now)
    {
        var cards = FileCard(boardDir, shot, now);
        foreach (var card in cards)
        {
            if (card.Image is not { } image) continue;
            image.Caption = name;
            if (image.OriginalWidth > 0 && image.OriginalHeight > 0)
                (card.W, card.H) = (image.OriginalWidth / TasteChecker.ItemScale, (image.OriginalHeight / TasteChecker.ItemScale) + BoardPlacement.CardHeader);
        }
        return cards;
    }

    /// The file as a pin, copied into the board (200 MB at most); nothing when it is not there or too large.
    private static List<BoardItem> PinCard(string boardDir, string? file, long now)
    {
        if (!Readable(file)) return [];
        try
        {
            var item = BoardItem.Create(BoardItemKind.FilePin, now);
            item.FilePin = BoardAssets.ImportFile(boardDir, file!, FilePinStorageMode.Embedded);
            (item.W, item.H) = (PinW, PinH);
            return [item];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab cards " + Path.GetFileName(file), e); // BoardFileTooLargeException is an IOException
            return [];
        }
    }

    /// A file that is there and is no link (a link could lead out of the session folder).
    private static bool Readable(string? file)
    {
        if (file is null || !File.Exists(file)) return false;
        try
        {
            return (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// The full path of `relative` when it is inside the session's folder; null otherwise (a session.json naming a file
    /// elsewhere is never read).
    private static string? Inside(LabSession s, string relative)
    {
        if (s.Folder.Length == 0 || relative.Length == 0) return null;
        try
        {
            string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(s.Folder));
            string full = Path.GetFullPath(Path.Combine(folder, relative));
            return full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string Relative(LabSession s, string full) => Path.GetRelativePath(s.Folder, full);

    private static bool Same(string a, string b) =>
        string.Equals(a.Replace('/', '\\'), b.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    /// An image card's size: the picture's aspect, its longer side ImageSide.
    private static (double W, double H) Fit(int width, int height)
    {
        if (width <= 0 || height <= 0) return (UnknownImageW, UnknownImageH);
        double scale = ImageSide / Math.Max(width, height);
        return (Math.Max(MinImageSide, width * scale), Math.Max(MinImageSide, height * scale));
    }
}
