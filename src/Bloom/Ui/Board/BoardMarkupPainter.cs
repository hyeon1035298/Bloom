using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Core;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// Draws what lies around and over the cards, in board coordinates: frames, links, pen strokes, stamps and pin
/// comments. Markup stuck to a card keeps board coordinates too (whoever moves the card moves it), and is not drawn
/// once its card is deleted.
internal sealed class BoardMarkupPainter : IBoardMarkupPainter
{
    private const double FrameRadius = 14;
    private const double StampHeight = 32;
    private const double PinRadius = 13;
    private const double BubbleMaxWidth = 190;
    private const int PaletteMax = 8;

    /// A teardrop whose point is at (0, 0) and whose round body is up and to the right of it.
    private static readonly Geometry Pin = Frozen("M 0,0 L 0,-13 A 13,13 0 1 1 13,0 Z");

    public BoardMarkupPainter()
    {
    }

    // ── frames ──────────────────────────────────────────────────────────────────────────────────
    public void DrawFrame(DrawingContext dc, BoardFrame frame, BoardDoc doc, bool selected, BoardCanvasColors colors)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(colors);
        var rect = FrameRect(frame);
        Color? tag = string.IsNullOrWhiteSpace(frame.ColorTag) ? null : ColorCss.Parse(frame.ColorTag);
        var bg = tag is { } t ? BoardPaintKit.Alpha(t, 0x16) : colors.FrameBg;
        var edge = selected ? BoardPaintKit.Line(colors.SelectionStroke, 2)
            : BoardPaintKit.Line(tag is { } line ? BoardPaintKit.Alpha(line, 0x70) : colors.FrameBorder, 1);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), edge, rect, FrameRadius, FrameRadius);

        // the title floats above the top-left corner
        int cards = doc.Items.Count(i => i.DeletedAt is null && i.FrameId == frame.Id);
        var chip = BoardPaintKit.Mix(colors.CardHeaderBg, colors.Text, 0.02);
        var title = BoardPaintKit.Text(
            frame.Title.Length > 0 ? frame.Title : Tr("이름 없는 프레임", "Untitled frame"),
            BoardPaintKit.Semi,
            12,
            colors.Text,
            Math.Max(40, rect.Width - 96));
        var count = BoardPaintKit.Text(Tr($"카드 {cards}", $"{cards} cards"), BoardPaintKit.Regular, 11, BoardPaintKit.Readable(colors.TextFaint, chip));
        var pill = new Rect(rect.X, rect.Y - 28, title.Width + count.Width + 40, 22);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(chip), BoardPaintKit.Line(selected ? colors.SelectionStroke : colors.CardBorder, 1), pill, 11, 11);
        double mid = pill.Y + (pill.Height / 2);
        dc.DrawEllipse(BoardPaintKit.Fill(tag ?? colors.Warn), null, new Point(pill.X + 12, mid), 4, 4);
        BoardPaintKit.DrawMid(dc, title, pill.X + 22, mid);
        BoardPaintKit.DrawMid(dc, count, pill.X + 30 + title.Width, mid);

        if (frame.ShowPaletteStrip) DrawFramePalette(dc, frame, doc, rect, colors);
    }

    private static void DrawFramePalette(DrawingContext dc, BoardFrame frame, BoardDoc doc, Rect rect, BoardCanvasColors colors)
    {
        var palette = Dominant(doc, frame.Id);
        if (palette.Count == 0) return;
        double width = Math.Min(28, (rect.Width - 24) / palette.Count);
        if (width < 4) return;
        var strip = new Rect(rect.X + 12, rect.Bottom - 22, width * palette.Count, 12);
        dc.PushClip(new RectangleGeometry(strip, 6, 6));
        for (int i = 0; i < palette.Count; i++)
            dc.DrawRectangle(BoardPaintKit.Fill(palette[i]), null, new Rect(strip.X + (i * width), strip.Y, width + 0.5, strip.Height));
        dc.Pop();
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(colors.CardBorder, 1), strip, 6, 6);
    }

    /// The colours that come up most among the frame's cards, a card's first colours counting most and near-equal ones
    /// counted together.
    private static List<Color> Dominant(BoardDoc doc, string frameId)
    {
        var found = new List<(Color Colour, int Weight)>();
        foreach (var item in doc.Items)
        {
            if (item.DeletedAt is not null || item.FrameId != frameId) continue;
            var hexes = item.Image?.PaletteHex ?? item.ColorToken?.PaletteHex;
            if (item.ColorToken is { SeedHex.Length: > 0 } token) Count(found, token.SeedHex, 6);
            if (hexes is null) continue;
            for (int i = 0; i < hexes.Count; i++) Count(found, hexes[i], Math.Max(1, 6 - i));
        }
        return found.OrderByDescending(f => f.Weight).Take(PaletteMax).Select(f => f.Colour).ToList();
    }

    private static void Count(List<(Color Colour, int Weight)> found, string hex, int weight)
    {
        if (ColorCss.Parse(hex) is not { } colour) return;
        for (int i = 0; i < found.Count; i++)
        {
            if (Oklch.Distance(found[i].Colour, colour) >= 0.05) continue;
            found[i] = (found[i].Colour, found[i].Weight + weight);
            return;
        }
        if (found.Count < 64) found.Add((colour, weight));
    }

    // ── links ───────────────────────────────────────────────────────────────────────────────────
    public void DrawLink(DrawingContext dc, BoardLink link, BoardDoc doc, BoardCanvasColors colors)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(colors);
        if (RectOf(doc, link.FromId) is not { } from || RectOf(doc, link.ToId) is not { } to) return;

        // out of the sides that face each other, whichever way has the wider gap
        double gapX = Math.Max(to.Left - from.Right, from.Left - to.Right);
        double gapY = Math.Max(to.Top - from.Bottom, from.Top - to.Bottom);
        var between = Centre(to) - Centre(from);
        Point start, end;
        Vector leave, arrive; // unit vectors pointing out of each end's side
        if (gapX >= gapY)
        {
            double way = between.X >= 0 ? 1 : -1;
            start = new Point(way > 0 ? from.Right : from.Left, Centre(from).Y);
            end = new Point(way > 0 ? to.Left : to.Right, Centre(to).Y);
            leave = new Vector(way, 0);
            arrive = new Vector(-way, 0);
        }
        else
        {
            double way = between.Y >= 0 ? 1 : -1;
            start = new Point(Centre(from).X, way > 0 ? from.Bottom : from.Top);
            end = new Point(Centre(to).X, way > 0 ? to.Top : to.Bottom);
            leave = new Vector(0, way);
            arrive = new Vector(0, -way);
        }
        // by the distance along the way it leaves, so two ends close together don't loop back on themselves
        double reach = Math.Clamp(Math.Abs((end - start) * leave) * 0.5, 24, 160);
        var neck = end + (arrive * 8);
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(start, false, false);
            g.BezierTo(start + (leave * reach), end + (arrive * reach), neck, true, true);
        }
        path.Freeze();
        dc.DrawGeometry(null, BoardPaintKit.Line(colors.LinkStroke, 1.8, dashed: link.Style == LinkStyle.DashedAiSource), path);

        var across = new Vector(-arrive.Y, arrive.X);
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(end, true, true);
            g.LineTo(end + (arrive * 10) + (across * 5), true, false);
            g.LineTo(end + (arrive * 10) - (across * 5), true, false);
        }
        head.Freeze();
        dc.DrawGeometry(BoardPaintKit.Fill(colors.LinkStroke), null, head);
        dc.DrawEllipse(BoardPaintKit.Fill(colors.Ground), BoardPaintKit.Line(colors.LinkStroke, 1.5), start, 3.5, 3.5);
    }

    // ── strokes ─────────────────────────────────────────────────────────────────────────────────
    public void DrawStroke(DrawingContext dc, BoardStroke stroke, BoardDoc doc, BoardCanvasColors colors)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(stroke);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(colors);
        var points = stroke.Points;
        if (points.Count == 0 || CardGone(doc, stroke.AttachedToItemId)) return;

        var colour = BoardPaintKit.Parse(stroke.ColorHex, colors.Danger);
        // pure black or white (the model's default) would vanish on one of the themes: the theme's ink instead
        if (colour is { R: 0, G: 0, B: 0 } or { R: 255, G: 255, B: 255 }) colour = BoardPaintKit.Alpha(colors.Text, colour.A);
        double opacity = double.IsFinite(stroke.Opacity) ? Math.Clamp(stroke.Opacity, 0.05, 1) : 1;
        bool highlighter = stroke.Tool == StrokeTool.Highlighter;
        if (highlighter && opacity > 0.9) opacity = 0.4;
        double width = double.IsFinite(stroke.Width) ? Math.Clamp(stroke.Width, 0.5, 64) : 2;
        var a = At(points[0]);
        var b = At(points[^1]);

        // the whole stroke is faded as one, so where it crosses itself it doesn't darken
        bool faded = opacity < 0.999;
        if (faded) dc.PushOpacity(opacity);
        switch (stroke.Tool)
        {
            case StrokeTool.Line:
                dc.DrawLine(BoardPaintKit.Line(colour, width), a, b);
                break;
            case StrokeTool.Arrow:
                DrawArrow(dc, BoardPaintKit.Line(colour, width), a, b, width);
                break;
            case StrokeTool.Rect:
                dc.DrawRoundedRectangle(null, BoardPaintKit.Line(colour, width), new Rect(a, b), 2, 2);
                break;
            case StrokeTool.Ellipse:
                dc.DrawEllipse(null, BoardPaintKit.Line(colour, width), new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), Math.Abs(b.X - a.X) / 2, Math.Abs(b.Y - a.Y) / 2);
                break;
            case StrokeTool.Highlighter:
                DrawSmooth(dc, BoardPaintKit.Line(colour, Math.Max(8, width), flat: true), points);
                break;
            default:
                DrawPen(dc, colour, width, points);
                break;
        }
        if (faded) dc.Pop();
    }

    private static void DrawArrow(DrawingContext dc, Pen pen, Point from, Point to, double width)
    {
        dc.DrawLine(pen, from, to);
        if ((to - from).Length < 1) return;
        double angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
        double length = Math.Max(11, width * 3.5);
        for (int side = -1; side <= 1; side += 2)
        {
            double turned = angle + (side * 0.5);
            dc.DrawLine(pen, to, new Point(to.X - (length * Math.Cos(turned)), to.Y - (length * Math.Sin(turned))));
        }
    }

    /// An even stroke is one smooth path; one with real pen pressure is drawn piece by piece, each as wide as its
    /// pressure says (0.5 is the stroke's own width).
    private static void DrawPen(DrawingContext dc, Color colour, double width, List<StrokePoint> points)
    {
        if (points.Count == 1)
        {
            dc.DrawEllipse(BoardPaintKit.Fill(colour), null, At(points[0]), width / 2, width / 2);
            return;
        }
        double low = double.MaxValue, high = double.MinValue;
        foreach (var point in points)
        {
            low = Math.Min(low, point.P);
            high = Math.Max(high, point.P);
        }
        if (high - low < 0.05)
        {
            DrawSmooth(dc, BoardPaintKit.Line(colour, width), points);
            return;
        }
        var from = At(points[0]);
        for (int i = 1; i < points.Count; i++)
        {
            double pressure = (points[i - 1].P + points[i].P) / 2;
            double w = width * Math.Clamp(0.5 + pressure, 0.4, 1.6);
            var to = i == points.Count - 1 ? At(points[i]) : Middle(points[i], points[i + 1]);
            var piece = new StreamGeometry();
            using (var g = piece.Open())
            {
                g.BeginFigure(from, false, false);
                g.QuadraticBezierTo(At(points[i]), to, true, true);
            }
            piece.Freeze();
            dc.DrawGeometry(null, BoardPaintKit.Line(colour, Math.Round(w * 4) / 4), piece);
            from = to;
        }
    }

    /// Quadratic curves through the midpoints, the points themselves as controls.
    private static void DrawSmooth(DrawingContext dc, Pen pen, List<StrokePoint> points)
    {
        if (points.Count == 1)
        {
            var only = At(points[0]);
            dc.DrawLine(pen, only, new Point(only.X + 0.01, only.Y));
            return;
        }
        var path = new StreamGeometry();
        using (var g = path.Open())
        {
            g.BeginFigure(At(points[0]), false, false);
            for (int i = 1; i < points.Count - 1; i++)
                g.QuadraticBezierTo(At(points[i]), Middle(points[i], points[i + 1]), true, true);
            g.LineTo(At(points[^1]), true, true);
        }
        path.Freeze();
        dc.DrawGeometry(null, pen, path);
    }

    // ── stamps ──────────────────────────────────────────────────────────────────────────────────
    public void DrawStamp(DrawingContext dc, BoardStamp stamp, BoardDoc doc, string boardDir, IBoardImageProvider images, BoardCanvasColors colors, Action requestRedraw)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(stamp);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(colors);
        if (CardGone(doc, stamp.AttachedToItemId)) return;
        var rect = new Rect(stamp.X, stamp.Y, stamp.W > 0 ? stamp.W : 92, stamp.H > 0 ? stamp.H : StampHeight);
        bool rotated = Math.Abs(stamp.Rotation % 360) > 0.01;
        if (rotated) dc.PushTransform(new RotateTransform(stamp.Rotation, rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)));

        if (!string.IsNullOrEmpty(stamp.CustomAssetHash))
        {
            int wanted = (int)Math.Clamp(rect.Width * 2, 64, 1024);
            if (images.GetImage(boardDir, stamp.CustomAssetHash, stamp.CustomAssetExtension ?? "png", wanted, requestRedraw) is { } picture)
                dc.DrawImage(picture, BoardPaintKit.Fit(picture, rect));
            else
                dc.DrawRoundedRectangle(BoardPaintKit.Fill(colors.FrameBg), BoardPaintKit.Line(colors.FrameBorder, 1, dashed: true), rect, 6, 6);
        }
        else DrawPackStamp(dc, stamp.StampKind ?? "", rect, colors);

        if (rotated) dc.Pop();
    }

    /// A stamp of the built-in pack: a double-ruled badge drawn 32 high, then scaled into the stamp's box.
    private static void DrawPackStamp(DrawingContext dc, string kind, Rect rect, BoardCanvasColors colors)
    {
        var (words, tick, hue) = StampOf(kind, colors.Dark);
        var ink = BoardPaintKit.Readable(hue, colors.CardBg);
        var text = BoardPaintKit.Text(words, BoardPaintKit.Bold, 14, ink);
        double tickRoom = tick ? 20 : 0;
        double width = Math.Max(62, Math.Ceiling(text.Width) + tickRoom + 30);
        double k = Math.Min(rect.Width / width, rect.Height / StampHeight);

        dc.PushTransform(new TranslateTransform(rect.X + ((rect.Width - (width * k)) / 2), rect.Y + ((rect.Height - (StampHeight * k)) / 2)));
        dc.PushTransform(new ScaleTransform(k, k));
        var outer = new Rect(1.6, 1.6, width - 3.2, StampHeight - 3.2);
        // a nearly opaque plate under the ink, so it reads over any picture
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(colors.CardBg, 0xEC)), null, outer, 6, 6);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(ink, 0x14)), BoardPaintKit.Line(ink, 2.2), outer, 6, 6);
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(BoardPaintKit.Alpha(ink, 0xB0), 0.9), new Rect(5, 5, width - 10, StampHeight - 10), 3.5, 3.5);
        double x = (width - text.Width - tickRoom) / 2;
        BoardPaintKit.DrawMid(dc, text, x, StampHeight / 2);
        if (tick)
        {
            double at = x + text.Width + 6;
            var pen = BoardPaintKit.Line(ink, 2.6);
            dc.DrawLine(pen, new Point(at, 16.5), new Point(at + 4.5, 21));
            dc.DrawLine(pen, new Point(at + 4.5, 21), new Point(at + 13.5, 11));
        }
        dc.Pop();
        dc.Pop();
    }

    /// The pack, with the other names the web viewer takes for the same stamps. A kind from a newer Bloom shows its name.
    private static (string Words, bool Tick, Color Hue) StampOf(string kind, bool dark)
    {
        var ok = BoardPaintKit.Rgb(dark ? 0x2BD37A : 0x0E793C);
        var fix = BoardPaintKit.Rgb(dark ? 0xF0716A : 0xB4232A);
        var ask = BoardPaintKit.Rgb(dark ? 0xF7B750 : 0x7A4E0B);
        var info = BoardPaintKit.Rgb(dark ? 0x6CB6F0 : 0x1F6FB0);
        var idea = BoardPaintKit.Rgb(dark ? 0xB9A6F5 : 0x5B3FB5);
        var plain = BoardPaintKit.Rgb(dark ? 0xBDBDC7 : 0x52525B);
        kind = kind.Trim(); // a blank kind is a plain 표시
        return kind switch
        {
            "approve" or "approved" or "ok" => (Tr("승인", "Approved"), true, ok),
            "revise" or "fix" or "edit" => (Tr("수정", "Revise"), false, fix),
            "question" or "ask" => (Tr("질문 ?", "Question ?"), false, ask),
            "star" => (Tr("중요 ★", "Important ★"), false, ask),
            "idea" => (Tr("아이디어", "Idea"), false, idea),
            "check" or "checked" => (Tr("확인", "Checked"), true, info),
            "good" or "like" => (Tr("좋음", "Good"), true, info),
            "hold" => (Tr("보류", "On hold"), false, plain),
            "" => (Tr("표시", "Mark"), false, plain),
            _ => (kind.Length > 8 ? kind[..8] : kind, false, plain),
        };
    }

    // ── pin comments ────────────────────────────────────────────────────────────────────────────
    /// The pin's point is at the comment's place; the author's initial is in its head and the words beside it.
    public void DrawPinComment(DrawingContext dc, BoardPinComment comment, BoardDoc doc, bool selected, BoardCanvasColors colors)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(comment);
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(colors);
        if (CardGone(doc, comment.TargetItemId)) return;

        var head = new Point(comment.X + PinRadius, comment.Y - PinRadius);
        var fill = comment.Resolved ? BoardPaintKit.Mix(colors.CardBg, colors.Ok, 0.24) : colors.Accent;
        var ink = comment.Resolved
            ? BoardPaintKit.Readable(colors.Ok, fill)
            : BoardPaintKit.Readable(BoardPaintKit.InkOn(fill), fill);
        if (selected) dc.DrawEllipse(null, BoardPaintKit.Line(colors.SelectionStroke, 2), head, PinRadius + 4, PinRadius + 4);
        dc.PushTransform(new TranslateTransform(comment.X, comment.Y));
        dc.DrawGeometry(BoardPaintKit.Fill(fill), BoardPaintKit.Line(comment.Resolved ? colors.Ok : colors.CardBg, 1.5), Pin);
        dc.Pop();
        if (comment.Resolved) BoardPaintKit.Glyph(dc, '', 12, ink, head);
        else BoardPaintKit.DrawCentered(dc, BoardPaintKit.Text(Initial(comment.Author), BoardPaintKit.Bold, 12, ink), head);

        DrawBubble(dc, comment, selected, colors);
    }

    /// The box of a pin comment's teardrop in board coordinates (its point at the bottom-left corner).
    public static Rect PinBounds(BoardPinComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        return new Rect(comment.X, comment.Y - (PinRadius * 2), PinRadius * 2, PinRadius * 2);
    }

    /// Where a pin comment's bubble (author line and words) lies in board coordinates, measured as it is drawn; null when
    /// the comment has no words and so no bubble. Hit tests use it.
    public static Rect? BubbleBounds(BoardPinComment comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        return LayOutBubble(comment, Colors.Transparent, Colors.Transparent) is { } bubble ? bubble.Box : null;
    }

    private static void DrawBubble(DrawingContext dc, BoardPinComment comment, bool selected, BoardCanvasColors colors)
    {
        var bg = comment.Resolved ? BoardPaintKit.Mix(colors.CardBg, colors.Ok, 0.12) : colors.CardBg;
        var faint = BoardPaintKit.Readable(colors.TextFaint, bg);
        var authorInk = comment.Resolved ? BoardPaintKit.Readable(colors.Ok, bg) : faint;
        if (LayOutBubble(comment, authorInk, comment.Resolved ? faint : colors.Text) is not { } bubble) return;
        var (author, text, box) = bubble;
        var edge = selected ? BoardPaintKit.Line(colors.SelectionStroke, 1.5)
            : BoardPaintKit.Line(comment.Resolved ? BoardPaintKit.Alpha(colors.Ok, 0x80) : colors.CardBorder, 1);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), edge, box, 8, 8);
        dc.DrawText(author, new Point(box.X + 9, box.Y + 5));
        dc.DrawText(text, new Point(box.X + 9, box.Y + 6 + author.Height));
    }

    /// The bubble beside the pin's head: its two texts and the box around them (the one measurement drawing and hit
    /// testing share).
    private static (FormattedText Author, FormattedText Text, Rect Box)? LayOutBubble(BoardPinComment comment, Color authorInk, Color textInk)
    {
        string words = comment.Text.Trim();
        if (words.Length == 0) return null;
        if (words.Length > 160) words = words[..160];
        var author = BoardPaintKit.Text(
            comment.Resolved ? Tr($"{comment.Author} 해결됨", $"{comment.Author}, resolved") : comment.Author,
            BoardPaintKit.Semi,
            10.5,
            authorInk,
            BubbleMaxWidth - 18);
        var text = BoardPaintKit.Text(words, BoardPaintKit.Regular, 11.5, textInk, BubbleMaxWidth - 18, 2);
        var at = new Point(comment.X + (PinRadius * 2) + 6, comment.Y - (PinRadius * 2));
        var box = new Rect(at.X, at.Y, Math.Max(author.Width, text.Width) + 18, author.Height + text.Height + 11);
        return (author, text, box);
    }

    private static string Initial(string author)
    {
        string name = author.Trim();
        return name.Length == 0 ? "?" : StringInfo.GetNextTextElement(name).ToUpperInvariant();
    }

    // ── shared ──────────────────────────────────────────────────────────────────────────────────
    /// Markup stuck to a card goes with it when the card is deleted.
    private static bool CardGone(BoardDoc doc, string? itemId) =>
        !string.IsNullOrEmpty(itemId) && doc.Items.Exists(i => i.Id == itemId && i.DeletedAt is not null);

    private static Rect FrameRect(BoardFrame f) => new(f.X, f.Y, Math.Max(80, f.W), Math.Max(80, f.H));

    /// Where a live card or a frame is; null when the id is neither.
    private static Rect? RectOf(BoardDoc doc, string id)
    {
        if (doc.Items.Find(i => i.Id == id && i.DeletedAt is null) is { } item)
            return new Rect(item.X, item.Y, Math.Max(40, item.W), Math.Max(40, item.H));
        return doc.Frames.Find(f => f.Id == id) is { } frame ? FrameRect(frame) : null;
    }

    private static Point Centre(Rect r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static Point At(StrokePoint p) => new(p.X, p.Y);

    private static Point Middle(StrokePoint a, StrokePoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static Geometry Frozen(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
