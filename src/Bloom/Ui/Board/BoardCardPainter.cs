using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// Draws a card in board coordinates: its shape (BoardCardFace), its title strip, the body of its kind, then the hover,
/// selection and chat-drop rings. Lines that mark state stay one screen pixel wide at any zoom.
internal sealed partial class BoardCardPainter : IBoardCardPainter
{
    private const double Pad = 12;
    private const int MaxShownText = 2000;

    /// A shape's side less than this shows nothing of a picture or a word.
    private const double LeastPicture = 8;

    private const char PictureGlyph = '\uE8B9', SidesGlyph = '\uE8AB', ResultsGlyph = '\uE8A9', ThisPcGlyph = '\uE7F4', CommentGlyph = '\uE90A';

    private readonly ConditionalWeakTable<string, MarkdownSummary> summaries = new();

    public BoardCardPainter()
    {
    }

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
        Rect card = BoardCardFace.Card(item), body = BoardCardFace.Body(item, doc);
        CornerRadius corners = BoardCardFace.Corners(item, doc);
        var paint = new CardPaint(dc, item, doc, boardDir, images, safeZoom, px, colors, requestRedraw, ToneOf(item, colors));
        bool rotated = Math.Abs(item.Rotation % 360) > 0.01;
        if (rotated) dc.PushTransform(new RotateTransform(item.Rotation, card.X + (card.Width / 2), card.Y + (card.Height / 2)));

        if (item.Kind == BoardItemKind.Sticky) DrawNote(paint, card, corners, hovered || selected);
        else
        {
            DrawShadow(dc, card, corners, hovered || selected, colors.Dark);
            var shape = BoardCardFace.Shape(card, corners);
            dc.DrawGeometry(BoardPaintKit.Fill(paint.Tone.Bg), null, shape);
            dc.PushClip(shape);
            if (body.Y > card.Y) DrawHeader(paint, card);
            if (body.Height > 1)
            {
                dc.PushClip(new RectangleGeometry(body));
                DrawBody(paint, body);
                dc.Pop();
            }
            dc.Pop();
            var line = BoardPaintKit.Line(hovered ? BoardPaintKit.Alpha(colors.Text, 0x55) : colors.CardBorder, px);
            BoardCardFace.Draw(dc, null, line, card, corners, -px / 2);
        }

        if (selected)
        {
            BoardCardFace.Draw(dc, null, BoardPaintKit.Line(colors.AccentSoft, 5 * px), card, corners, 3 * px);
            BoardCardFace.Draw(dc, null, BoardPaintKit.Line(colors.SelectionStroke, 1.5 * px), card, corners, 0.5 * px);
        }
        if (BoardCardFace.IsBare(item, doc)) BoardEdgeMarks.Draw(dc, item, doc, colors);
        if (dropHighlighted) DrawDropHighlight(paint, card, corners);
        if (rotated) dc.Pop();
    }

    private static void DrawShadow(DrawingContext dc, Rect card, CornerRadius corners, bool raised, bool dark)
    {
        var brush = BoardPaintKit.Fill(Color.FromArgb(dark ? (byte)0x34 : (byte)0x12, 0x08, 0x08, 0x10));
        double r = corners.TopLeft;
        dc.DrawRoundedRectangle(brush, null, new Rect(card.X - 1, card.Y + 2, card.Width + 2, card.Height + 1), r + 1, r + 1);
        if (raised) dc.DrawRoundedRectangle(brush, null, new Rect(card.X - 4, card.Y + 3, card.Width + 8, card.Height + 5), r + 4, r + 4);
    }

    private static CardTone ToneOf(BoardItem item, BoardCanvasColors c)
    {
        if (item.Kind == BoardItemKind.Sticky)
        {
            var paper = BoardPaper.Of(item.Sticky?.ColorSlot);
            var soft = BoardPaintKit.Readable(BoardPaintKit.Mix(paper.Ink, paper.Ground, 0.25), paper.Ground);
            return new CardTone(paper.Ground, paper.Ink, soft, soft, paper.Ground);
        }
        var chip = BoardPaintKit.Mix(c.CardBg, c.Text, 0.08);
        return new CardTone(c.CardBg, c.Text, c.TextDim, BoardPaintKit.Readable(c.TextFaint, chip), chip);
    }

    private void DrawHeader(in CardPaint p, Rect card)
    {
        const double HostMost = 128;
        var dc = p.Dc;
        var tone = p.Tone;
        Color tag = BoardCardHeader.TagGround(p.Colors);
        BoardCardHeader.Icon(dc, card, p.Item.Kind, tone.Dim);
        string name = NameOf(p.Item);
        double right = BoardCardHeader.Start(card);
        if (p.Item.Locked) right = BoardCardHeader.Glyph(dc, card, right, G.Pin, tone.Dim);
        if (BoardSourceHost.Of(p.Doc, p.Item.Id) is { } host && BoardCardHeader.HasRoom(card, right))
            right = BoardCardHeader.Tag(dc, card, right, host, tag, tone.Ink, Math.Min(HostMost, card.Width * 0.4), G.Link);
        if (p.Item.Kind == BoardItemKind.Ui && BoardCardHeader.HasRoom(card, right))
            right = BoardCardHeader.Tag(dc, card, right, Tr("라이브", "Live"), tag, tone.Ink);
        if (LeaseOn(p.Item) is { } lease && BoardCardHeader.HasRoom(card, right))
            right = BoardCardHeader.Tag(dc, card, right, Tr($"{lease.Nickname} 편집 중", $"{lease.Nickname} is editing"), PeerGround(p.Colors), p.Colors.PeerBadgeText, card.Width * 0.45, G.Pen);
        if (SeedOf(p.Item, p.Colors) is { } seed && BoardCardHeader.HasRoom(card, right))
            right = BoardCardHeader.Note(dc, card, right, ColorBook.Hex(seed), tone.Ink, name, code: true);
        if (HeaderNote(p.Item) is { } note && BoardCardHeader.HasRoom(card, right))
            right = BoardCardHeader.Note(dc, card, right, note, tone.Faint, name);
        BoardCardHeader.Name(dc, card, right, name, tone.Ink);
    }

    /// The peers' blue is a little light for small words: deepened until a tag's words read on it.
    private static Color PeerGround(BoardCanvasColors c)
    {
        var ground = c.PeerBadgeBg;
        for (int i = 0; i < 6 && ColorBook.Contrast(c.PeerBadgeText, ground) < 4.5; i++) ground = BoardPaintKit.Mix(ground, BoardPaintKit.NearBlack, 0.08);
        return ground;
    }

    /// What a card is headed with: its caption or its own name, and its kind only when it has none.
    private string NameOf(BoardItem item) => item.Kind switch
    {
        BoardItemKind.Image when item.Image?.Caption?.Trim() is { Length: > 0 } caption => caption,
        BoardItemKind.Typo when item.Typo?.FontFamily?.Trim() is { Length: > 0 } family => family,
        BoardItemKind.FilePin when !string.IsNullOrWhiteSpace(item.FilePin?.FileName) => Path.GetFileName(item.FilePin.FileName),
        BoardItemKind.Markdown when MarkdownName(item.Markdown) is { Length: > 0 } title => title,
        BoardItemKind.Ui when !string.IsNullOrWhiteSpace(item.Ui?.Title) => item.Ui.Title,
        _ => BoardPanelKit.KindLabel(item.Kind),
    };

    /// What stands faint at the title strip's end.
    private static string? HeaderNote(BoardItem item) => item.Kind switch
    {
        BoardItemKind.Image when string.IsNullOrWhiteSpace(item.Image?.Caption) && item.Image is { OriginalWidth: > 0, OriginalHeight: > 0 } image => $"{image.OriginalWidth}×{image.OriginalHeight}",
        BoardItemKind.ColorToken when item.ColorToken is { } token => BoardPanelKit.ColorSource(token.SourceMode),
        BoardItemKind.Compare when item.Compare is { Mode: CompareMode.Split } c => $"{Math.Round(Math.Clamp(c.SplitRatio, 0, 1) * 100)}%",
        BoardItemKind.Markdown when !string.IsNullOrWhiteSpace(item.Markdown?.LinkedMdPath) => Path.GetFileName(item.Markdown.LinkedMdPath),
        BoardItemKind.AiTask when item.AiTask is { } a => SourceName(a),
        _ => null,
    };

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
            case BoardItemKind.AiTask:
                DrawAiTask(p, body);
                break;
            case BoardItemKind.Sticky:
            case BoardItemKind.Ui:
                break; // a note is its paper (DrawNote); a live card's controls are drawn over the body by the canvas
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
        if (area.Width < LeastPicture || area.Height < LeastPicture) return;
        var centre = new Point(area.X + (area.Width / 2), area.Y + (area.Height / 2));
        bool both = area.Height >= 52;
        BoardPaintKit.Glyph(p.Dc, glyph, 18, p.Tone.Faint, both ? new Point(centre.X, centre.Y - 11) : centre);
        if (both)
            BoardPaintKit.DrawCentered(p.Dc, BoardPaintKit.Text(words, BoardPaintKit.Regular, 12, p.Tone.Faint, area.Width - 12), new Point(centre.X, centre.Y + 12));
    }

    // ── image ───────────────────────────────────────────────────────────────────────────────────
    /// The whole picture, its colours under it, and on the picture the filter it is seen through and, in a card without
    /// a title strip, its caption.
    private void DrawImageCard(in CardPaint p, Rect body)
    {
        const double Inset = 8, PlateTall = BoardPaintKit.PillHeight + (Inset * 2), PlatesWide = 120;
        var image = p.Item.Image;
        if (image is null) return;
        Rect? strip = BoardImageStrip.Of(p.Item, p.Doc);
        var area = strip is { } foot ? new Rect(body.X, body.Y, body.Width, foot.Y - body.Y) : body;
        Rect plates = area;
        if (Load(p, image.AssetHash, image.Extension, area.Width) is { } source)
        {
            Rect shown = BoardPaintKit.Fit(source, area);
            DrawFiltered(p.Dc, source, shown, image.Filter);
            if (shown is { Width: >= PlatesWide, Height: > PlateTall }) plates = shown; // else they start from the card's edges
        }
        else
        {
            p.Dc.DrawRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, area);
            DrawPlaceholder(p, area, PictureGlyph, image.AssetHash.Length == 0 ? Tr("이미지 없음", "No image") : Tr("이미지 불러오는 중", "Loading image"));
        }

        if (plates.Height > PlateTall)
        {
            double left = plates.X + Inset;
            if (image.Filter != ImageFilter.Normal)
                left += BoardPaintKit.Pill(p.Dc, left, plates.Y + Inset, BoardImageFilters.NameOf(image.Filter), BoardPaintKit.Plate, BoardPaintKit.OffWhite, plates.Width / 2) + Inset;
            if (BoardCardFace.IsBare(p.Item, p.Doc) && image.Caption?.Trim() is { Length: > 0 } caption && plates.Right - left > 40)
                DrawPlate(p, caption, plates.Right - Inset, plates.Y + Inset, true, plates.Right - Inset - left);
        }

        if (strip is not { } room) return;
        foreach (var (hex, place) in BoardImageStrip.Swatches(image, room))
            p.Dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Parse(hex, p.Tone.Faint)), BoardPaintKit.Line(p.Colors.CardBorder, p.Px), place, 4, 4);
    }

    /// Words on a dark plate that read over any picture; `x` is its right edge when `alignRight`.
    private static void DrawPlate(in CardPaint p, string words, double x, double y, bool alignRight, double maxWidth)
    {
        if (alignRight) x -= BoardPaintKit.PillWidth(words, maxWidth, false);
        BoardPaintKit.Pill(p.Dc, x, y, words, BoardPaintKit.Plate, BoardPaintKit.OffWhite, maxWidth);
    }

    // ── file pin ────────────────────────────────────────────────────────────────────────────────
    private static void DrawFilePin(in CardPaint p, Rect body)
    {
        const double Band = 18, InfoTall = 44, PlaceMost = 200;
        var pin = p.Item.FilePin;
        if (pin is null) return;
        var preview = Load(p, pin.PreviewThumbHash, "png", body.Width);
        bool tall = preview is not null && body.Height >= 140;
        Rect thumb, info;
        if (tall)
        {
            thumb = new Rect(body.X + Pad, body.Y + 4, Math.Max(LeastPicture, body.Width - (Pad * 2)), Math.Max(LeastPicture, body.Height - InfoTall - 20));
            info = new Rect(body.X + Pad, thumb.Bottom + 6, Math.Max(LeastPicture, body.Width - (Pad * 2)), InfoTall);
        }
        else
        {
            double side = Math.Max(12, Math.Min(56, Math.Min(body.Height - 14, body.Width - (Pad * 2))));
            thumb = new Rect(body.X + Pad, body.Y + ((body.Height - side) / 2), side, side);
            info = new Rect(thumb.Right + 11, body.Y + ((body.Height - InfoTall) / 2), Math.Max(0, body.Right - thumb.Right - 11 - Pad), InfoTall);
        }

        var dc = p.Dc;
        dc.PushClip(new RectangleGeometry(thumb, 8, 8));
        dc.DrawRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, thumb);
        if (preview is not null) dc.DrawImage(preview, BoardPaintKit.Fit(preview, thumb));
        else BoardPaintKit.Glyph(dc, G.Document, Math.Min(22, thumb.Height * 0.5), p.Tone.Faint, new Point(thumb.X + (thumb.Width / 2), thumb.Y + (thumb.Height * 0.36)));
        string extension = pin.Extension.Length > 5 ? pin.Extension[..5] : pin.Extension;
        if (extension.Length > 0 && thumb.Height >= 32)
        {
            var band = new Rect(thumb.X, thumb.Bottom - Band, thumb.Width, Band);
            dc.DrawRectangle(BoardPaintKit.Fill(BoardPaintKit.Plate), null, band);
            var text = BoardPaintKit.Text(extension.ToUpperInvariant(), BoardPaintKit.Semi, 12, BoardPaintKit.OffWhite, band.Width - 4);
            BoardPaintKit.DrawCentered(dc, text, new Point(band.X + (band.Width / 2), band.Y + (band.Height / 2)));
        }
        dc.Pop();

        if (info.Width < 24) return;
        // the title strip has its name
        BoardPaintKit.Words(dc, BoardPanelKit.BytesLabel(pin.Bytes), BoardPaintKit.Semi, 13, p.Tone.Ink, info.X, info.Y + 10, info.Width);
        bool embedded = pin.StorageMode == FilePinStorageMode.Embedded;
        string place = embedded ? Tr("보드에 내장", "In the board") : Tr("로컬 전용", "This PC only");
        if (BoardPaintKit.PillWidth(place, PlaceMost, true) > info.Width) return;
        BoardPaintKit.Pill(
            dc, info.X, info.Y + 33 - (BoardPaintKit.PillHeight / 2), place, p.Tone.Chip, p.Tone.Dim, PlaceMost, embedded ? '\0' : ThisPcGlyph, embedded ? p.Colors.Ok : null);
    }

    // ── AI task ─────────────────────────────────────────────────────────────────────────────────
    private static void DrawAiTask(in CardPaint p, Rect body)
    {
        var task = p.Item.AiTask;
        if (task is null) return;
        var dc = p.Dc;
        double x = body.X + 14, width = Math.Max(8, body.Width - 28), y = body.Y + 6;
        string label = BoardTaskState.Word(task.Status);
        Color dot = BoardTaskState.Tint(task.Status, p.Colors);
        dc.DrawEllipse(BoardPaintKit.Fill(BoardPaintKit.Alpha(dot, 0x38)), null, new Point(x + 7, y + 9), 7, 7);
        dc.DrawEllipse(BoardPaintKit.Fill(dot), null, new Point(x + 7, y + 9), 4, 4);
        BoardPaintKit.Words(dc, label, BoardPaintKit.Semi, 13, p.Tone.Ink, x + 22, y + 9, Math.Max(8, width - 22));
        y += 26;

        int results = task.ResultItemIds.Count;
        bool pill = results > 0 && body.Height >= 56;
        double bottom = body.Bottom - (pill ? BoardPaintKit.PillHeight + 16 : 6);
        if (!string.IsNullOrWhiteSpace(task.Summary) && bottom - y >= 12)
        {
            string words = task.Summary.Length > MaxShownText ? task.Summary[..MaxShownText] : task.Summary;
            var text = BoardPaintKit.Text(words, BoardPaintKit.Regular, 13, p.Tone.Dim, width, 100);
            text.LineHeight = 19;
            text.MaxTextHeight = Math.Max(19, bottom - y);
            dc.DrawText(text, new Point(x, y));
        }
        if (pill)
            BoardPaintKit.Pill(dc, x, body.Bottom - BoardPaintKit.PillHeight - 10, Tr($"결과 카드 {results}개", $"{results} result cards"), p.Tone.Chip, p.Tone.Dim, width, ResultsGlyph);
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
    private static void DrawDropHighlight(in CardPaint p, Rect card, CornerRadius corners)
    {
        var dc = p.Dc;
        double out4 = 4 * p.Px;
        var accent = p.Colors.SelectionStroke;
        BoardCardFace.Draw(dc, BoardPaintKit.Fill(p.Colors.SelectionFill), BoardPaintKit.Line(BoardPaintKit.Alpha(accent, 0x50), 8 * p.Px), card, corners, out4);
        BoardCardFace.Draw(dc, null, BoardPaintKit.Line(accent, 2.5 * p.Px, dashed: true), card, corners, out4);

        // the badge keeps its size on screen
        string words = Tr("놓으면 코멘트로 첨부", "Drop to attach as a comment");
        double width = BoardPaintKit.PillWidth(words, 260, true);
        dc.PushTransform(new TranslateTransform(card.X + (card.Width / 2), card.Y - out4));
        dc.PushTransform(new ScaleTransform(p.Px, p.Px));
        BoardPaintKit.Pill(dc, -width / 2, -BoardPaintKit.PillHeight / 2, words, accent, BoardPaintKit.Readable(BoardPaintKit.InkOn(accent), accent), 260, CommentGlyph);
        dc.Pop();
        dc.Pop();
    }

    /// What every part of one card's drawing needs.
    private readonly record struct CardPaint(
        DrawingContext Dc,
        BoardItem Item,
        BoardDoc Doc,
        string BoardDir,
        IBoardImageProvider Images,
        double Zoom,
        double Px,
        BoardCanvasColors Colors,
        Action Redraw,
        CardTone Tone);

    /// A card's ground, the inks that read on it, and the ground of a chip on it.
    private readonly record struct CardTone(Color Bg, Color Ink, Color Dim, Color Faint, Color Chip);
}
