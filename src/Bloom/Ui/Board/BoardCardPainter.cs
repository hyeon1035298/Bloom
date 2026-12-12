using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// Frozen brushes, pens, typefaces, text and pill drawing shared by the board's painters and its inline editor, so a
/// redraw makes no new brush or pen for what it has drawn before. UI thread only.
internal static class BoardPaintKit
{
    public static readonly Color OffWhite = Color.FromRgb(0xFA, 0xFA, 0xFA);
    public static readonly Color NearBlack = Color.FromRgb(0x14, 0x14, 0x18);

    public const double PillHeight = 18;

    private const int CacheCap = 1024;
    /// 96 DPI. FormattedText lays out in Ideal mode, so zoomed words stay even on any monitor scale.
    private const double PixelsPerDip = 1.0;
    private const double PillTextSize = 10.5;
    private const double PillPad = 7;
    private const double PillLead = 13;

    public static readonly Typeface Regular = Face(Theme.Sans, FontWeights.Normal);
    public static readonly Typeface Medium = Face(Theme.Sans, FontWeights.Medium);
    public static readonly Typeface Semi = Face(Theme.Sans, FontWeights.SemiBold);
    public static readonly Typeface Bold = Face(Theme.Sans, FontWeights.Bold);
    public static readonly Typeface Mono = Face(Theme.Mono, FontWeights.Normal);
    public static readonly Typeface Icons = Face(Theme.IconFont, FontWeights.Normal);

    private static readonly Dictionary<Color, SolidColorBrush> BrushCache = new();
    private static readonly Dictionary<(Color Color, int Width, bool Dashed, bool Flat), Pen> PenCache = new();

    public static Typeface Face(FontFamily family, FontWeight weight) => new(family, FontStyles.Normal, weight, FontStretches.Normal);

    public static SolidColorBrush Fill(Color color)
    {
        if (BrushCache.TryGetValue(color, out var hit)) return hit;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        if (BrushCache.Count >= CacheCap) BrushCache.Clear();
        BrushCache[color] = brush;
        return brush;
    }

    /// A pen `width` wide (kept to a hundredth), round-capped unless `flat`.
    public static Pen Line(Color color, double width, bool dashed = false, bool flat = false)
    {
        var key = (color, Math.Max(1, (int)Math.Round(width * 100)), dashed, flat);
        if (PenCache.TryGetValue(key, out var hit)) return hit;
        var cap = flat ? PenLineCap.Flat : PenLineCap.Round;
        var pen = new Pen(Fill(color), key.Item2 / 100.0) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        if (dashed)
        {
            pen.DashStyle = new DashStyle([3.0, 2.5], 0);
            pen.DashCap = PenLineCap.Round;
        }
        pen.Freeze();
        if (PenCache.Count >= CacheCap) PenCache.Clear();
        PenCache[key] = pen;
        return pen;
    }

    public static Color Alpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    /// `a` moved `t` (0 to 1) of the way to `b`, opaque.
    public static Color Mix(Color a, Color b, double t)
    {
        byte M(byte x, byte y) => (byte)Math.Round(x + ((y - x) * t));
        return Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    /// `ink` as it is when it reads at `min`:1 on the opaque `ground`, else moved toward off-white or near-black until it does.
    public static Color Readable(Color ink, Color ground, double min = 4.5)
    {
        var solid = ColorPair.Over(ink, ground);
        if (ColorBook.Contrast(solid, ground) >= min) return solid;
        var target = InkOn(ground);
        for (int i = 1; i < 10; i++)
        {
            var mixed = Mix(solid, target, i / 10.0);
            if (ColorBook.Contrast(mixed, ground) >= min) return mixed;
        }
        return target;
    }

    /// Off-white or near-black, whichever reads better on `ground`.
    public static Color InkOn(Color ground) =>
        ColorBook.Contrast(OffWhite, ground) >= ColorBook.Contrast(NearBlack, ground) ? OffWhite : NearBlack;

    public static Color Parse(string? text, Color fallback) =>
        string.IsNullOrWhiteSpace(text) ? fallback : ColorCss.Parse(text) ?? fallback;

    /// The sticky note tones of a slot; the web viewer (styles.css --st-*) draws the same ones.
    public static (Color Bg, Color Top, Color Ink) StickyTones(StickyColor slot, bool dark) => dark
        ? slot switch
        {
            StickyColor.Rose => (Rgb(0x5A2A3A), Rgb(0x683244), Rgb(0xF9D3DF)),
            StickyColor.Mint => (Rgb(0x1F4D3A), Rgb(0x275A45), Rgb(0xC9F1DD)),
            StickyColor.Sky => (Rgb(0x1F4460), Rgb(0x27506F), Rgb(0xCDE6F8)),
            StickyColor.Lavender => (Rgb(0x3F3565), Rgb(0x4A3F74), Rgb(0xE1D8FA)),
            StickyColor.Neutral => (Rgb(0x3F3F46), Rgb(0x4A4A52), Rgb(0xECEDEE)),
            _ => (Rgb(0x57471C), Rgb(0x65531F), Rgb(0xF8E9B8)),
        }
        : slot switch
        {
            StickyColor.Rose => (Rgb(0xF9CFDB), Rgb(0xF4BFCE), Rgb(0x4A1525)),
            StickyColor.Mint => (Rgb(0xC5EBD6), Rgb(0xB3E2C8), Rgb(0x0F3A26)),
            StickyColor.Sky => (Rgb(0xC6E2F6), Rgb(0xB3D7F1), Rgb(0x0F3350)),
            StickyColor.Lavender => (Rgb(0xDDD3F7), Rgb(0xCFC3F2), Rgb(0x2A1F52)),
            StickyColor.Neutral => (Rgb(0xE4E4E7), Rgb(0xD8D8DD), Rgb(0x27272A)),
            _ => (Rgb(0xF8E39B), Rgb(0xF3D983), Rgb(0x3B2F0A)),
        };

    public static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// Text laid out in at most `maxWidth` (0: as wide as it is) and `maxLines` lines, cut with an ellipsis.
    public static FormattedText Text(string text, Typeface face, double size, Color color, double maxWidth = 0, int maxLines = 1)
    {
        if (maxLines == 1 && text.Contains('\n')) text = text.Replace('\r', ' ').Replace('\n', ' ');
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, Math.Clamp(size, 1, 800), Fill(color), PixelsPerDip);
        if (maxWidth > 0)
        {
            formatted.MaxTextWidth = Math.Max(1, maxWidth);
            formatted.MaxLineCount = Math.Max(1, maxLines);
            formatted.Trimming = TextTrimming.CharacterEllipsis;
        }
        return formatted;
    }

    /// Draws `text` from `x`, centred on `midY`.
    public static void DrawMid(DrawingContext dc, FormattedText text, double x, double midY) => dc.DrawText(text, new Point(x, midY - (text.Height / 2)));

    public static void DrawCentered(DrawingContext dc, FormattedText text, Point centre) =>
        dc.DrawText(text, new Point(centre.X - (text.Width / 2), centre.Y - (text.Height / 2)));

    public static void Glyph(DrawingContext dc, char glyph, double size, Color color, Point centre) =>
        DrawCentered(dc, Text(glyph.ToString(), Icons, size, color), centre);

    public static double PillWidth(string label, double maxWidth, bool lead)
    {
        double extra = (PillPad * 2) + (lead ? PillLead : 0);
        return Math.Ceiling(Text(label, Medium, PillTextSize, OffWhite, Math.Max(8, maxWidth - extra)).Width) + extra;
    }

    /// A rounded label with its left edge at `x`, with a glyph or a dot before its words when given. Returns its width.
    public static double Pill(DrawingContext dc, double x, double y, string label, Color bg, Color ink, double maxWidth = 220, char glyph = '\0', Color? dot = null)
    {
        bool lead = glyph != '\0' || dot is not null;
        double extra = (PillPad * 2) + (lead ? PillLead : 0);
        var text = Text(label, Medium, PillTextSize, ink, Math.Max(8, maxWidth - extra));
        double width = Math.Ceiling(text.Width) + extra;
        double mid = y + (PillHeight / 2);
        dc.DrawRoundedRectangle(Fill(bg), null, new Rect(x, y, width, PillHeight), PillHeight / 2, PillHeight / 2);
        if (glyph != '\0') Glyph(dc, glyph, 10, ink, new Point(x + PillPad + 4, mid));
        else if (dot is { } d) dc.DrawEllipse(Fill(d), null, new Point(x + PillPad + 3, mid), 3, 3);
        DrawMid(dc, text, x + PillPad + (lead ? PillLead : 0), mid);
        return width;
    }

    /// The largest rectangle of the picture's shape inside `area`, centred.
    public static Rect Fit(ImageSource source, Rect area)
    {
        if (source.Width <= 0 || source.Height <= 0) return area;
        double k = Math.Min(area.Width / source.Width, area.Height / source.Height);
        double w = source.Width * k, h = source.Height * k;
        return new Rect(area.X + ((area.Width - w) / 2), area.Y + ((area.Height - h) / 2), w, h);
    }
}

/// Draws a card in board coordinates: the frame, the 26-unit header strip, the body of its kind, then the hover,
/// selection and chat-drop rings. Lines that mark state stay one screen pixel wide at any zoom.
internal sealed partial class BoardCardPainter : IBoardCardPainter
{
    private const double Radius = 10;
    private const double Header = Bloom.Board.App.BoardPlacement.CardHeader;
    private const double Pad = 12;
    private const int MaxShownText = 2000;
    private const int MaxPreviewLines = 40;

    private readonly ConditionalWeakTable<string, MarkdownSummary> summaries = new();

    public BoardCardPainter()
    {
    }

    public double HeaderHeight => Header;

    /// The soft locks heard from the share, by card id (the window's live map).
    public IReadOnlyDictionary<string, EditingLease>? ActiveLeases { get; set; }

    public void DrawCard(
        DrawingContext dc,
        BoardItem item,
        BoardDoc doc,
        string boardDir,
        IBoardImageProvider images,
        double zoom,
        bool selected,
        bool hovered,
        bool dropHighlighted,
        BoardCanvasColors colors,
        Action requestRedraw)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(colors);
        if (item.DeletedAt is not null) return;

        double safeZoom = zoom > 0 ? zoom : 1;
        double px = 1 / safeZoom;
        var card = new Rect(item.X, item.Y, Math.Max(40, item.W), Math.Max(40, item.H));
        var paint = new CardPaint(dc, item, boardDir, images, safeZoom, px, colors, requestRedraw, ToneOf(item, colors));
        bool rotated = Math.Abs(item.Rotation % 360) > 0.01;
        if (rotated) dc.PushTransform(new RotateTransform(item.Rotation, card.X + (card.Width / 2), card.Y + (card.Height / 2)));

        DrawShadow(dc, card, hovered || selected, colors.Dark);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(paint.Tone.Bg), null, card, Radius, Radius);
        dc.PushClip(new RectangleGeometry(card, Radius, Radius));
        DrawHeader(paint, card, doc);
        var body = new Rect(card.X, card.Y + Header, card.Width, Math.Max(0, card.Height - Header));
        if (body.Height > 1)
        {
            dc.PushClip(new RectangleGeometry(body));
            DrawBody(paint, body);
            dc.Pop();
        }
        dc.Pop();

        var edge = hovered ? BoardPaintKit.Alpha(colors.Text, 0x55) : colors.CardBorder;
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(edge, px), Rect.Inflate(card, -px / 2, -px / 2), Radius, Radius);
        if (selected)
        {
            dc.DrawRoundedRectangle(null, BoardPaintKit.Line(colors.AccentSoft, 5 * px), Rect.Inflate(card, 3 * px, 3 * px), Radius + (3 * px), Radius + (3 * px));
            dc.DrawRoundedRectangle(null, BoardPaintKit.Line(colors.SelectionStroke, 1.5 * px), Rect.Inflate(card, 0.5 * px, 0.5 * px), Radius, Radius);
        }
        if (dropHighlighted) DrawDropHighlight(paint, card);
        if (rotated) dc.Pop();
    }

    private static void DrawShadow(DrawingContext dc, Rect card, bool raised, bool dark)
    {
        var ink = Color.FromArgb(dark ? (byte)0x34 : (byte)0x12, 0x08, 0x08, 0x10);
        var brush = BoardPaintKit.Fill(ink);
        dc.DrawRoundedRectangle(brush, null, new Rect(card.X - 1, card.Y + 2, card.Width + 2, card.Height + 1), Radius + 1, Radius + 1);
        if (raised) dc.DrawRoundedRectangle(brush, null, new Rect(card.X - 4, card.Y + 3, card.Width + 8, card.Height + 5), Radius + 4, Radius + 4);
    }

    private static CardTone ToneOf(BoardItem item, BoardCanvasColors c)
    {
        if (item.Kind == BoardItemKind.Sticky)
        {
            var (bg, top, ink) = BoardPaintKit.StickyTones(item.Sticky?.ColorSlot ?? StickyColor.Amber, c.Dark);
            var soft = BoardPaintKit.Readable(BoardPaintKit.Mix(ink, top, 0.18), top);
            return new CardTone(bg, top, BoardPaintKit.Alpha(ink, 0x24), ink, soft, soft, BoardPaintKit.Mix(bg, ink, 0.1));
        }
        var chip = BoardPaintKit.Mix(c.CardBg, c.Text, 0.08);
        return new CardTone(c.CardBg, c.CardHeaderBg, c.CardBorder, c.Text, c.TextDim, BoardPaintKit.Readable(c.TextFaint, chip), chip);
    }

    private static void DrawHeader(in CardPaint p, Rect card, BoardDoc doc)
    {
        var dc = p.Dc;
        var tone = p.Tone;
        double mid = card.Y + (Header / 2);
        dc.DrawRectangle(BoardPaintKit.Fill(tone.Header), null, new Rect(card.X, card.Y, card.Width, Header));
        dc.DrawRectangle(BoardPaintKit.Fill(tone.Rule), null, new Rect(card.X, card.Y + Header - p.Px, card.Width, p.Px));
        DrawKindGlyph(p, new Point(card.X + 15, mid));

        double left = card.X + 27, right = card.Right - 8;
        if (p.Item.Locked)
        {
            BoardPaintKit.Glyph(dc, '', 11, tone.Dim, new Point(right - 6, mid));
            right -= 18;
        }
        string? url = BoardMcpBackend.SourceUrlOf(doc, p.Item.Id);
        if (!string.IsNullOrWhiteSpace(url) && right - left > 96)
        {
            string host = HostOf(url);
            double max = Math.Min(128, (right - left) * 0.45);
            double width = BoardPaintKit.PillWidth(host, max, true);
            BoardPaintKit.Pill(dc, right - width, mid - (BoardPaintKit.PillHeight / 2), host, tone.Chip, tone.Dim, max, '');
            right -= width + 6;
        }
        if (p.Item.Kind == BoardItemKind.Ui && right - left > 96)
        {
            // a live card says so beside its title, in the accent's soft shade
            string live = Tr("라이브", "Live");
            double width = BoardPaintKit.PillWidth(live, 80, false);
            BoardPaintKit.Pill(dc, right - width, mid - (BoardPaintKit.PillHeight / 2), live, p.Colors.AccentSoft, p.Colors.AccentChipText, 80);
            right -= width + 6;
        }
        if (HeaderNote(p.Item) is { } note && right - left > 130)
        {
            var text = BoardPaintKit.Text(note, BoardPaintKit.Regular, 10.5, tone.Faint, (right - left) * 0.4);
            BoardPaintKit.DrawMid(dc, text, right - text.Width, mid);
            right -= text.Width + 8;
        }
        if (right - left > 12)
            BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(TitleOf(p.Item), BoardPaintKit.Semi, 11.5, tone.Ink, right - left), left, mid);
    }

    private static void DrawKindGlyph(in CardPaint p, Point centre)
    {
        if (p.Item.Kind == BoardItemKind.AiTask)
        {
            var dc = p.Dc;
            dc.PushTransform(new TranslateTransform(centre.X - 6, centre.Y - 6));
            dc.PushTransform(new ScaleTransform(0.5, 0.5));
            dc.DrawGeometry(BoardPaintKit.Fill(p.Tone.Dim), null, Sparkle);
            dc.Pop();
            dc.Pop();
            return;
        }
        char glyph = p.Item.Kind switch
        {
            BoardItemKind.Image => '',
            BoardItemKind.ColorToken => '',
            BoardItemKind.Compare => '',
            BoardItemKind.Typo => '',
            BoardItemKind.FilePin => '',
            BoardItemKind.Markdown => '',
            _ => '',
        };
        BoardPaintKit.Glyph(p.Dc, glyph, 12, p.Tone.Dim, centre);
    }

    private static readonly Geometry Sparkle = Theme.SparkleGeometry();

    private static string TitleOf(BoardItem item) => item.Kind switch
    {
        BoardItemKind.Image when item.Image is { Caption: { Length: > 0 } caption } => caption,
        BoardItemKind.Image => item.Image is { OriginalWidth: > 0, OriginalHeight: > 0 } image
            ? Tr($"이미지 {image.OriginalWidth}×{image.OriginalHeight}", $"Image {image.OriginalWidth}×{image.OriginalHeight}")
            : Tr("이미지", "Image"),
        BoardItemKind.ColorToken => Tr("컬러 토큰", "Color token"),
        BoardItemKind.Compare => Tr("A/B 비교", "A/B compare"),
        BoardItemKind.Typo => string.IsNullOrWhiteSpace(item.Typo?.FontFamily) ? Tr("타이포", "Type specimen") : item.Typo.FontFamily,
        BoardItemKind.FilePin => string.IsNullOrWhiteSpace(item.FilePin?.FileName) ? Tr("파일", "File") : Path.GetFileName(item.FilePin.FileName),
        BoardItemKind.Markdown => string.IsNullOrWhiteSpace(item.Markdown?.LinkedMdPath) ? Tr("마크다운", "Markdown") : Path.GetFileName(item.Markdown.LinkedMdPath),
        BoardItemKind.Sticky => Tr("포스트잇", "Sticky note"),
        BoardItemKind.AiTask => Tr("AI 작업", "AI task"),
        BoardItemKind.Ui => item.Ui?.Title ?? "",
        _ => Tr("카드", "Card"),
    };

    private static string? HeaderNote(BoardItem item) => item.Kind switch
    {
        BoardItemKind.Compare when item.Compare is { Mode: CompareMode.Split } c => $"{Math.Round(Math.Clamp(c.SplitRatio, 0, 1) * 100)}%",
        BoardItemKind.AiTask when item.AiTask is { } a => SourceName(a),
        _ => null,
    };

    private static string HostOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return Tr("출처", "Source");
        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
    }

    private void DrawBody(in CardPaint p, Rect body)
    {
        switch (p.Item.Kind)
        {
            case BoardItemKind.Image:
                DrawImageCard(p, body);
                break;
            case BoardItemKind.ColorToken:
                DrawColorToken(p, body);
                break;
            case BoardItemKind.Compare:
                DrawCompare(p, body);
                break;
            case BoardItemKind.Typo:
                DrawTypo(p, body);
                break;
            case BoardItemKind.FilePin:
                DrawFilePin(p, body);
                break;
            case BoardItemKind.Markdown:
                DrawMarkdown(p, body);
                break;
            case BoardItemKind.Sticky:
                DrawSticky(p, body);
                break;
            case BoardItemKind.AiTask:
                DrawAiTask(p, body);
                break;
            case BoardItemKind.Ui:
                break; // the live card's controls are drawn over the body by the canvas, not painted here
        }
    }

    /// The asset at about the size it covers on screen; null while it is being decoded or when there is none.
    private static ImageSource? Load(in CardPaint p, string? hash, string? extension, double worldWidth)
    {
        if (string.IsNullOrEmpty(hash)) return null;
        int wanted = (int)Math.Clamp(Math.Ceiling(worldWidth * p.Zoom), 64, 4096);
        return p.Images.GetImage(p.BoardDir, hash, string.IsNullOrEmpty(extension) ? "png" : extension, wanted, p.Redraw);
    }

    private static void DrawPlaceholder(in CardPaint p, Rect area, char glyph, string words)
    {
        if (area.Width < 8 || area.Height < 8) return;
        var centre = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        bool both = area.Height >= 52;
        BoardPaintKit.Glyph(p.Dc, glyph, 18, p.Tone.Faint, both ? new Point(centre.X, centre.Y - 10) : centre);
        if (both)
            BoardPaintKit.DrawCentered(p.Dc, BoardPaintKit.Text(words, BoardPaintKit.Regular, 11, p.Tone.Faint, area.Width - 12), new Point(centre.X, centre.Y + 12));
    }

    // ── image ───────────────────────────────────────────────────────────────────────────────────
    private void DrawImageCard(in CardPaint p, Rect body)
    {
        var image = p.Item.Image;
        if (image is null) return;
        bool strip = image.PaletteHex.Count > 0 && body.Height > 56;
        var area = strip ? new Rect(body.X, body.Y, body.Width, body.Height - 24) : body;
        p.Dc.DrawRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, area);
        if (Load(p, image.AssetHash, image.Extension, area.Width) is { } source)
            DrawFiltered(p.Dc, source, BoardPaintKit.Fit(source, area), image.Filter);
        else
            DrawPlaceholder(p, area, '', image.AssetHash.Length == 0 ? Tr("이미지 없음", "No image") : Tr("이미지 불러오는 중", "Loading image"));

        if (FilterName(image.Filter) is { } name && area.Height > 30)
            BoardPaintKit.Pill(p.Dc, area.X + 8, area.Y + 8, name, BoardPaintKit.Alpha(BoardPaintKit.NearBlack, 0xE0), BoardPaintKit.OffWhite, area.Width - 16);

        if (strip) DrawSwatches(p, image.PaletteHex, new Rect(body.X + 10, area.Bottom + 5, Math.Max(8, body.Width - 20), 14));
    }

    private static void DrawSwatches(in CardPaint p, List<string> palette, Rect row)
    {
        int count = Math.Min(palette.Count, 8);
        const double gap = 4;
        double width = (row.Width - (gap * (count - 1))) / count;
        if (width <= 1) return;
        for (int i = 0; i < count; i++)
        {
            var swatch = new Rect(row.X + (i * (width + gap)), row.Y, width, row.Height);
            p.Dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Parse(palette[i], p.Tone.Faint)), BoardPaintKit.Line(p.Colors.CardBorder, p.Px), swatch, 3, 3);
        }
    }

    private static string? FilterName(ImageFilter filter) => filter switch
    {
        ImageFilter.ValueL => Tr("명도", "Value"),
        ImageFilter.Protan => Tr("CVD 적색", "CVD protan"),
        ImageFilter.Deutan => Tr("CVD 녹색", "CVD deutan"),
        ImageFilter.Tritan => Tr("CVD 청색", "CVD tritan"),
        ImageFilter.FlipH => Tr("좌우 반전", "Flipped"),
        ImageFilter.FlipV => Tr("상하 반전", "Upside down"),
        _ => null,
    };

    // ── file pin ────────────────────────────────────────────────────────────────────────────────
    private static void DrawFilePin(in CardPaint p, Rect body)
    {
        var pin = p.Item.FilePin;
        if (pin is null) return;
        var preview = Load(p, pin.PreviewThumbHash, "png", body.Width);
        bool tall = preview is not null && body.Height >= 140;
        Rect thumb, info;
        if (tall)
        {
            thumb = new Rect(body.X + 10, body.Y + 10, Math.Max(8, body.Width - 20), Math.Max(8, body.Height - 62));
            info = new Rect(body.X + 10, thumb.Bottom + 6, Math.Max(8, body.Width - 20), 40);
        }
        else
        {
            double side = Math.Max(12, Math.Min(52, Math.Min(body.Height - 16, body.Width - 20)));
            thumb = new Rect(body.X + 10, body.Y + ((body.Height - side) / 2), side, side);
            info = new Rect(thumb.Right + 10, body.Y + ((body.Height - 40) / 2), Math.Max(0, body.Right - thumb.Right - 20), 40);
        }

        var dc = p.Dc;
        dc.PushClip(new RectangleGeometry(thumb, 8, 8));
        dc.DrawRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, thumb);
        if (preview is not null) dc.DrawImage(preview, BoardPaintKit.Fit(preview, thumb));
        else BoardPaintKit.Glyph(dc, '', Math.Min(22, thumb.Height * 0.5), p.Tone.Faint, new Point(thumb.X + (thumb.Width / 2), thumb.Y + (thumb.Height * 0.4)));
        string extension = pin.Extension.Length > 5 ? pin.Extension[..5] : pin.Extension;
        if (extension.Length > 0 && thumb.Height >= 28)
        {
            var band = new Rect(thumb.X, thumb.Bottom - 15, thumb.Width, 15);
            dc.DrawRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(BoardPaintKit.NearBlack, 0xE0)), null, band);
            var text = BoardPaintKit.Text(extension.ToUpperInvariant(), BoardPaintKit.Bold, 9, BoardPaintKit.OffWhite, band.Width - 4);
            BoardPaintKit.DrawCentered(dc, text, new Point(band.X + (band.Width / 2), band.Y + (band.Height / 2)));
        }
        dc.Pop();

        if (info.Width < 24) return;
        string name = pin.FileName.Length > 0 ? Path.GetFileName(pin.FileName) : Tr("이름 없는 파일", "Unnamed file");
        BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(name, BoardPaintKit.Semi, 12.5, p.Tone.Ink, info.Width), info.X, info.Y + 10);
        var size = BoardPaintKit.Text(SizeText(pin.Bytes), BoardPaintKit.Regular, 11, p.Tone.Dim, info.Width);
        double rowMid = info.Y + 30;
        BoardPaintKit.DrawMid(dc, size, info.X, rowMid);
        double at = info.X + size.Width + 8;
        bool embedded = pin.StorageMode == FilePinStorageMode.Embedded;
        if (info.Right - at < 40) return;
        BoardPaintKit.Pill(
            dc,
            at,
            rowMid - (BoardPaintKit.PillHeight / 2),
            embedded ? Tr("보드에 내장", "In the board") : Tr("로컬 전용", "This PC only"),
            p.Tone.Chip,
            p.Tone.Dim,
            info.Right - at,
            embedded ? '\0' : '',
            embedded ? p.Colors.Ok : null);
    }

    private static string SizeText(long bytes)
    {
        const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
        double b = Math.Max(0, bytes);
        var c = CultureInfo.InvariantCulture;
        if (b < kb) return b.ToString("0", c) + " B";
        if (b < mb) return (b / kb).ToString("0", c) + " KB";
        if (b < gb) return (b / mb).ToString("0.#", c) + " MB";
        return (b / gb).ToString("0.#", c) + " GB";
    }

    // ── markdown ────────────────────────────────────────────────────────────────────────────────
    private void DrawMarkdown(in CardPaint p, Rect body)
    {
        var markdown = p.Item.Markdown;
        if (markdown is null) return;
        var dc = p.Dc;
        double x = body.X + Pad, width = Math.Max(8, body.Width - (Pad * 2)), y = body.Y + 8;
        double titleWidth = width;

        // a lease heard from the share comes before the one stored on the card
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        EditingLease? lease = ActiveLeases?.TryGetValue(p.Item.Id, out var liveLease) == true && liveLease.LeaseUntilUtcMs > nowMs
            ? liveLease
            : markdown.EditingBy is { } stored && stored.IsHeld(nowMs) ? stored : null;
        if (lease is not null)
        {
            string who = Tr($"{lease.Nickname} 편집 중", $"{lease.Nickname} is editing");
            double max = width * 0.55;
            double badge = BoardPaintKit.PillWidth(who, max, true);
            // the theme's peer blue is a little light for small words: deepened until the badge text reads
            var bg = p.Colors.PeerBadgeBg;
            for (int i = 0; i < 6 && ColorBook.Contrast(p.Colors.PeerBadgeText, bg) < 4.5; i++) bg = BoardPaintKit.Mix(bg, BoardPaintKit.NearBlack, 0.08);
            BoardPaintKit.Pill(dc, x + width - badge, y, who, bg, p.Colors.PeerBadgeText, max, '');
            titleWidth = Math.Max(8, width - badge - 8);
        }

        string title = markdown.Title.Length > 0 ? markdown.Title : Tr("제목 없음", "Untitled");
        var head = BoardPaintKit.Text(title, BoardPaintKit.Semi, 14, p.Tone.Ink, titleWidth);
        dc.DrawText(head, new Point(x, y));
        y += head.Height + 6;

        var summary = summaries.GetValue(markdown.Text, Summarize);
        if (summary.Total > 0)
        {
            var count = BoardPaintKit.Text(Tr($"{summary.Done} / {summary.Total} 완료", $"{summary.Done} / {summary.Total} done"), BoardPaintKit.Regular, 11, p.Tone.Faint);
            double bar = width - count.Width - 8;
            if (bar > 12)
            {
                dc.DrawRoundedRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, new Rect(x, y + 5, bar, 5), 2.5, 2.5);
                if (summary.Done > 0)
                    dc.DrawRoundedRectangle(BoardPaintKit.Fill(p.Colors.Ok), null, new Rect(x, y + 5, Math.Max(5, bar * summary.Done / summary.Total), 5), 2.5, 2.5);
            }
            BoardPaintKit.DrawMid(dc, count, x + width - count.Width, y + 7.5);
            y += 21;
        }

        if (summary.Lines.Count == 0)
        {
            dc.DrawText(BoardPaintKit.Text(Tr("내용 없음", "Empty"), BoardPaintKit.Regular, 12, p.Tone.Faint, width), new Point(x, y));
            return;
        }
        foreach (var line in summary.Lines)
        {
            if (y >= body.Bottom - 4) break;
            y += DrawMarkdownLine(p, line, x, y, width);
        }
    }

    private static double DrawMarkdownLine(in CardPaint p, MarkdownLine line, double x, double y, double width)
    {
        var dc = p.Dc;
        if (line.Kind == MarkdownLineKind.Task)
        {
            var box = new Rect(x + 0.5, y + 3.5, 12, 12);
            if (line.Checked)
            {
                dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(p.Colors.Ok, 0x30)), BoardPaintKit.Line(p.Colors.Ok, 1), box, 3, 3);
                BoardPaintKit.Glyph(dc, '', 9, p.Colors.Ok, new Point(box.X + 6, box.Y + 6));
            }
            else dc.DrawRoundedRectangle(null, BoardPaintKit.Line(p.Tone.Faint, 1), box, 3, 3);
            var task = BoardPaintKit.Text(line.Text, BoardPaintKit.Regular, 12, line.Checked ? p.Tone.Faint : p.Tone.Ink, width - 19);
            dc.DrawText(task, new Point(x + 19, y + 1.5));
            return 21;
        }
        if (line.Kind == MarkdownLineKind.Bullet)
        {
            dc.DrawEllipse(BoardPaintKit.Fill(p.Tone.Faint), null, new Point(x + 5, y + 9.5), 2, 2);
            dc.DrawText(BoardPaintKit.Text(line.Text, BoardPaintKit.Regular, 12, p.Tone.Dim, width - 15), new Point(x + 15, y + 1.5));
            return 20;
        }
        var face = line.Kind switch
        {
            MarkdownLineKind.Heading => BoardPaintKit.Semi,
            MarkdownLineKind.Code => BoardPaintKit.Mono,
            _ => BoardPaintKit.Regular,
        };
        var ink = line.Kind == MarkdownLineKind.Heading ? p.Tone.Ink : p.Tone.Dim;
        var text = BoardPaintKit.Text(line.Text, face, line.Kind == MarkdownLineKind.Code ? 11 : 12, ink, width, line.Kind == MarkdownLineKind.Plain ? 3 : 1);
        dc.DrawText(text, new Point(x, y + 1.5));
        return text.Height + 4;
    }

    private static MarkdownSummary Summarize(string text)
    {
        int done = 0, total = 0;
        bool fence = false;
        var lines = new List<MarkdownLine>();
        void Keep(MarkdownLineKind kind, string words, bool isChecked = false)
        {
            if (lines.Count < MaxPreviewLines) lines.Add(new MarkdownLine(kind, words.Length > 300 ? words[..300] : words, isChecked));
        }
        foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.StartsWith("```") || line.StartsWith("~~~"))
            {
                fence = !fence;
                continue;
            }
            if (line.IsEmpty) continue;
            if (fence)
            {
                if (lines.Count < MaxPreviewLines) Keep(MarkdownLineKind.Code, line.ToString());
                continue;
            }
            string whole = line.ToString();
            var task = TaskPattern().Match(whole);
            if (task.Success)
            {
                bool isChecked = task.Groups[1].Value is "x" or "X";
                total++;
                if (isChecked) done++;
                if (lines.Count < MaxPreviewLines) Keep(MarkdownLineKind.Task, Plain(task.Groups[2].Value), isChecked);
                continue;
            }
            if (lines.Count >= MaxPreviewLines) continue; // the checklist is still counted to the end
            if (whole[0] == '#') Keep(MarkdownLineKind.Heading, Plain(whole.TrimStart('#').Trim()));
            else if (whole.Length > 2 && whole[0] is '-' or '*' or '+' && whole[1] == ' ') Keep(MarkdownLineKind.Bullet, Plain(whole[2..]));
            else Keep(MarkdownLineKind.Plain, Plain(whole));
        }
        return new MarkdownSummary(done, total, lines);
    }

    private static string Plain(string markdown) =>
        LinkPattern().Replace(markdown, "$1").Replace("**", "").Replace("__", "").Replace("`", "");

    [GeneratedRegex(@"^(?:[-*+]|\d{1,9}[.)])\s+\[([ xX])\](?:\s+(.*))?$")]
    private static partial Regex TaskPattern();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkPattern();

    // ── sticky ──────────────────────────────────────────────────────────────────────────────────
    private static void DrawSticky(in CardPaint p, Rect body)
    {
        var sticky = p.Item.Sticky;
        if (sticky is null) return;
        bool empty = string.IsNullOrWhiteSpace(sticky.Text);
        string words = empty ? Tr("내용 없음", "Empty") : sticky.Text.Length > MaxShownText ? sticky.Text[..MaxShownText] : sticky.Text;
        var text = BoardPaintKit.Text(words, BoardPaintKit.Semi, 13.5, empty ? p.Tone.Faint : p.Tone.Ink, body.Width - (Pad * 2), 200);
        text.LineHeight = 20;
        text.MaxTextHeight = Math.Max(20, body.Height - 14);
        p.Dc.DrawText(text, new Point(body.X + Pad, body.Y + 8));
    }

    // ── AI task ─────────────────────────────────────────────────────────────────────────────────
    private static void DrawAiTask(in CardPaint p, Rect body)
    {
        var task = p.Item.AiTask;
        if (task is null) return;
        var dc = p.Dc;
        double x = body.X + Pad, width = Math.Max(8, body.Width - (Pad * 2)), y = body.Y + 8;
        var (label, dot) = task.Status switch
        {
            AiTaskStatus.NeedsApproval => (Tr("승인 대기", "Needs approval"), p.Colors.Warn),
            AiTaskStatus.Question => (Tr("질문", "Question"), p.Colors.PeerBadgeBg),
            AiTaskStatus.Done => (Tr("완료", "Done"), p.Colors.Ok),
            AiTaskStatus.Failed => (Tr("실패", "Failed"), p.Colors.Danger),
            _ => (Tr("실행 중", "Running"), p.Colors.Accent),
        };
        dc.DrawEllipse(BoardPaintKit.Fill(BoardPaintKit.Alpha(dot, 0x38)), null, new Point(x + 5, y + 9), 7, 7);
        dc.DrawEllipse(BoardPaintKit.Fill(dot), null, new Point(x + 5, y + 9), 4, 4);
        BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(label, BoardPaintKit.Semi, 12.5, p.Tone.Ink, width - 18), x + 18, y + 9);
        y += 26;

        int results = task.ResultItemIds.Count;
        bool pill = results > 0 && body.Height >= 56;
        double bottom = body.Bottom - (pill ? BoardPaintKit.PillHeight + 14 : 6);
        if (!string.IsNullOrWhiteSpace(task.Summary) && bottom - y >= 12)
        {
            string words = task.Summary.Length > MaxShownText ? task.Summary[..MaxShownText] : task.Summary;
            var text = BoardPaintKit.Text(words, BoardPaintKit.Regular, 12, p.Tone.Dim, width, 100);
            text.LineHeight = 18;
            text.MaxTextHeight = Math.Max(18, bottom - y);
            dc.DrawText(text, new Point(x, y));
        }
        if (pill)
            BoardPaintKit.Pill(dc, x, body.Bottom - BoardPaintKit.PillHeight - 9, Tr($"결과 카드 {results}개", $"{results} result cards"), p.Tone.Chip, p.Tone.Dim, width, '');
    }

    private static string SourceName(BoardAiTask task)
    {
        if (!string.IsNullOrWhiteSpace(task.LabKind)) return task.LabKind;
        return task.SourceKind switch
        {
            AiTaskSource.Lab => Tr("디자인 실험실", "Design lab"),
            AiTaskSource.ExternalThread => Tr("외부 스레드", "External thread"),
            _ => Tr("AI 채팅", "AI chat"),
        };
    }

    // ── chat drop ───────────────────────────────────────────────────────────────────────────────
    private static void DrawDropHighlight(in CardPaint p, Rect card)
    {
        var dc = p.Dc;
        double out4 = 4 * p.Px;
        var ring = Rect.Inflate(card, out4, out4);
        var accent = p.Colors.SelectionStroke;
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(p.Colors.SelectionFill), BoardPaintKit.Line(BoardPaintKit.Alpha(accent, 0x50), 8 * p.Px), ring, Radius + out4, Radius + out4);
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(accent, 2.5 * p.Px, dashed: true), ring, Radius + out4, Radius + out4);

        // the badge keeps its size on screen
        string words = Tr("놓으면 댓글로 첨부", "Drop to attach as a comment");
        double width = BoardPaintKit.PillWidth(words, 260, true);
        dc.PushTransform(new TranslateTransform(card.X + (card.Width / 2), card.Y - out4));
        dc.PushTransform(new ScaleTransform(p.Px, p.Px));
        BoardPaintKit.Pill(dc, -width / 2, -BoardPaintKit.PillHeight / 2, words, accent, BoardPaintKit.Readable(BoardPaintKit.InkOn(accent), accent), 260, '');
        dc.Pop();
        dc.Pop();
    }

    /// What every part of one card's drawing needs.
    private readonly record struct CardPaint(
        DrawingContext Dc,
        BoardItem Item,
        string BoardDir,
        IBoardImageProvider Images,
        double Zoom,
        double Px,
        BoardCanvasColors Colors,
        Action Redraw,
        CardTone Tone);

    /// A card's surface and the inks that read on it.
    private readonly record struct CardTone(Color Bg, Color Header, Color Rule, Color Ink, Color Dim, Color Faint, Color Chip);

    private enum MarkdownLineKind
    {
        Plain,
        Heading,
        Bullet,
        Task,
        Code,
    }

    private readonly record struct MarkdownLine(MarkdownLineKind Kind, string Text, bool Checked);

    private sealed record MarkdownSummary(int Done, int Total, List<MarkdownLine> Lines);
}
