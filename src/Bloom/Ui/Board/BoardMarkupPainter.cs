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
    /// The side of a stamp's box in which its capsule has its own size; in another box it is larger or smaller with it.
    private const double StampSide = 72;

    /// The web viewer stores a stamp in a box as high as its capsule, not in a square: this high for one of its own size,
    /// and always more than WebStampShape times as wide.
    private const double WebStampTall = 32, WebStampShape = 1.5;

    /// How far a stamp's capsule may reach past its box across: a long word keeps its size.
    private const double StampReach = 1.4;

    /// How a stamp of the pack is set down, in degrees: a hand never puts one straight.
    private const double StampTilt = -7;

    /// A stamp's capsule in its own size: how high it is, the room before its icon, the icon, the room between it and
    /// the word, the word's size and the room after it.
    private const double CapsuleTall = 30, CapsuleLead = 11, CapsuleIcon = 13, CapsuleGap = 7, CapsuleWord = 13.5, CapsuleEnd = 13;

    /// The size of a frame's name, and the room the dot of its colour takes before it.
    internal const double FrameNameSize = 13.5;

    private const double TagRoom = 14;

    private const double PinRadius = 13;
    private const double BubbleMaxWidth = 190;
    private const int PaletteMax = 8;

    /// A teardrop whose point is at (0, 0) and whose round body is up and to the right of it.
    private static readonly Geometry Pin = BoardPaintKit.Frozen(Geometry.Parse("M 0,0 L 0,-13 A 13,13 0 1 1 13,0 Z"));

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
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), edge, rect, BoardCardFace.Radius, BoardCardFace.Radius);

        // the name, and how many cards it has behind it
        const double CountGap = 7;
        var at = NameAt(frame);
        double x = at.X, mid = at.Y;
        if (tag is { } dot) dc.DrawEllipse(BoardPaintKit.Fill(dot), null, new Point(x - TagRoom + 4, mid), 4, 4);
        int cards = doc.Items.Count(i => i.DeletedAt is null && i.FrameId == frame.Id);
        var count = BoardPaintKit.Text(cards.ToString(CultureInfo.CurrentCulture), BoardPaintKit.Regular, FrameNameSize, BoardPaintKit.Readable(colors.TextFaint, colors.Ground));
        var title = BoardPaintKit.Text(
            frame.Title.Length > 0 ? frame.Title : Tr("이름 없는 프레임", "Untitled frame"),
            BoardPaintKit.Semi,
            FrameNameSize,
            selected ? colors.Text : colors.TextDim,
            Math.Max(40, rect.Right - x - count.Width - CountGap));
        BoardPaintKit.DrawMid(dc, title, x, mid);
        BoardPaintKit.DrawMid(dc, count, x + title.Width + CountGap, mid);

        if (frame.ShowPaletteStrip) DrawFramePalette(dc, frame, doc, rect, colors);
    }

    /// Where a frame's name starts, on the middle of its line: on the board over the top-left corner, after the dot of the
    /// frame's colour when it has one.
    internal static Point NameAt(BoardFrame frame)
    {
        const double Rise = 14;
        bool tagged = !string.IsNullOrWhiteSpace(frame.ColorTag) && ColorCss.Parse(frame.ColorTag) is not null;
        return new Point(frame.X + 2 + (tagged ? TagRoom : 0), frame.Y - Rise);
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
        var rect = StampBox(stamp);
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
        else DrawPackStamp(dc, BoardStampLook.Of(stamp.StampKind), rect);

        if (rotated) dc.Pop();
    }

    /// Whether `world` is on the stamp as it is drawn: on its capsule, or in the box of one with a picture of its own.
    public static bool HitsStamp(BoardStamp stamp, Point world)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        Rect box = StampBox(stamp);
        if (!string.IsNullOrEmpty(stamp.CustomAssetHash)) return box.Contains(world);
        var (width, _, place) = CapsuleOf(BoardStampLook.Of(stamp.StampKind), box, stamp.Rotation);
        if (!place.HasInverse) return false;
        place.Invert();
        Point at = place.Transform(world);
        const double Round = CapsuleTall / 2;
        return (at - new Point(Math.Clamp(at.X, Round, width - Round), Round)).Length <= Round;
    }

    /// The upright box round the stamp as it is drawn, without its shadow.
    public static Rect StampOutline(BoardStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        Rect box = StampBox(stamp);
        if (!string.IsNullOrEmpty(stamp.CustomAssetHash)) return box;
        var (width, scale, place) = CapsuleOf(BoardStampLook.Of(stamp.StampKind), box, stamp.Rotation);
        const double Round = CapsuleTall / 2;
        var outline = new Rect(place.Transform(new Point(Round, Round)), place.Transform(new Point(width - Round, Round)));
        outline.Inflate(Round * scale, Round * scale);
        return outline;
    }

    private static Rect StampBox(BoardStamp stamp) => new(stamp.X, stamp.Y, stamp.W > 0 ? stamp.W : StampSide, stamp.H > 0 ? stamp.H : StampSide);

    /// The capsule of a stamp of the built-in pack: how wide it is in its own measure (CapsuleTall high), its scale on
    /// the board, and where it stands there, tilted about the box's middle and `turned` with the stamp.
    private static (double Width, double Scale, Matrix Place) CapsuleOf(BoardStampLook look, Rect box, double turned)
    {
        double width = CapsuleLead + CapsuleIcon + CapsuleGap + Math.Ceiling(BoardPaintKit.SizeOf(look.Word, BoardPaintKit.Semi, CapsuleWord).Width) + CapsuleEnd;
        double own = box.Width > box.Height * WebStampShape ? box.Height / WebStampTall : Math.Min(box.Width, box.Height) / StampSide;
        double scale = Math.Min(own, box.Width * StampReach / width);
        var place = Matrix.Identity;
        place.Translate(-width / 2, -CapsuleTall / 2);
        place.Scale(scale, scale);
        place.Rotate(StampTilt + turned);
        place.Translate(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        return (width, scale, place);
    }

    /// A stamp of the built-in pack: a capsule with its icon and its word. Its own turn is on `dc` already.
    private static void DrawPackStamp(DrawingContext dc, BoardStampLook look, Rect rect)
    {
        const double Tall = CapsuleTall;
        var (width, _, place) = CapsuleOf(look, rect, turned: 0);
        dc.PushTransform(new MatrixTransform(place));
        for (int step = 2; step >= 1; step--) // its shadow, the farther the fainter
            dc.DrawRoundedRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(BoardPaintKit.NearBlack, step == 2 ? (byte)0x20 : (byte)0x38)), null, new Rect(step, step * 2, width - (step * 2), Tall), Tall / 2, Tall / 2);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(look.Ground), null, new Rect(0, 0, width, Tall), Tall / 2, Tall / 2);
        BoardPaintKit.Glyph(dc, look.Glyph, CapsuleIcon, look.Ink, new Point(CapsuleLead + (CapsuleIcon / 2), Tall / 2));
        BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(look.Word, BoardPaintKit.Semi, CapsuleWord, look.Ink), CapsuleLead + CapsuleIcon + CapsuleGap, Tall / 2);
        dc.Pop();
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
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), edge, box, BoardCardFace.PictureRadius, BoardCardFace.PictureRadius);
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
            12,
            authorInk,
            BubbleMaxWidth - 18);
        var text = BoardPaintKit.Text(words, BoardPaintKit.Regular, 12, textInk, BubbleMaxWidth - 18, 2);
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
}
