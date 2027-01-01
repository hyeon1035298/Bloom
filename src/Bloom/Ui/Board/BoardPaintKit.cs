using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// Frozen brushes, pens, typefaces, text and pill drawing shared by the board's painters and its inline editor, so a
/// redraw makes no new brush or pen for what it has drawn before.
internal static class BoardPaintKit
{
    public static readonly Color OffWhite = Color.FromRgb(0xFA, 0xFA, 0xFA);
    public static readonly Color NearBlack = Color.FromRgb(0x14, 0x14, 0x18);

    /// The ground of words laid over a picture, whatever it shows.
    public static readonly Color Plate = Alpha(NearBlack, 0xC4);

    public const double PillHeight = 20, PillRadius = 6;

    private const int CacheCap = 1024;
    /// 96 DPI. FormattedText lays out in Ideal mode, so zoomed words stay even on any monitor scale.
    private const double PixelsPerDip = 1.0;
    private const double PillTextSize = 12;
    private const double PillPad = 7;
    private const double PillLead = 15;

    public static readonly Typeface Regular = Face(Theme.Sans, FontWeights.Normal);
    public static readonly Typeface Medium = Face(Theme.Sans, FontWeights.Medium);
    public static readonly Typeface Semi = Face(Theme.Sans, FontWeights.SemiBold);
    public static readonly Typeface Bold = Face(Theme.Sans, FontWeights.Bold);
    public static readonly Typeface Mono = Face(Theme.Mono, FontWeights.Normal);
    public static readonly Typeface Icons = Face(Theme.IconFont, FontWeights.Normal);

    /// A check mark in a box of 24 by 24: a short stroke down and a long one up, as one filled shape.
    public static readonly Geometry Tick = Frozen(Geometry.Parse("F1 M3.5 12.5 L5.5 10.5 L9.5 14.5 L18.5 5.5 L20.5 7.5 L9.5 18.5 Z"));

    public const double TickBox = 24;

    // each thread that paints (the UI's, and the one that draws the boards' small pictures) keeps its own
    [ThreadStatic] private static Dictionary<Color, SolidColorBrush>? brushes;
    [ThreadStatic] private static Dictionary<(Color Color, int Width, bool Dashed, bool Flat), Pen>? pens;

    [ThreadStatic] private static Dictionary<(string Words, Typeface Face, double Size), Size>? sizes;
    [ThreadStatic] private static Dictionary<(char Glyph, double Size), Vector>? glyphCentres;

    private static Dictionary<(string Words, Typeface Face, double Size), Size> SizeCache => sizes ??= new();

    private static Dictionary<Color, SolidColorBrush> BrushCache => brushes ??= new();

    private static Dictionary<(Color Color, int Width, bool Dashed, bool Flat), Pen> PenCache => pens ??= new();

    public static Typeface Face(FontFamily family, FontWeight weight) => new(family, FontStyles.Normal, weight, FontStretches.Normal);

    public static Geometry Frozen(Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        geometry.Freeze();
        return geometry;
    }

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

    /// How large one line of words is when nothing cuts it. Laying words out is most of what a redraw costs, so a size is
    /// kept for the next one.
    public static Size SizeOf(string words, Typeface face, double size)
    {
        var key = (words, face, size);
        if (SizeCache.TryGetValue(key, out var hit)) return hit;
        var text = Text(words, face, size, NearBlack);
        if (SizeCache.Count >= CacheCap) SizeCache.Clear();
        return SizeCache[key] = new Size(text.Width, text.Height);
    }

    /// One line of words round `centre`.
    public static void Centered(DrawingContext dc, string words, Typeface face, double size, Color color, Point centre)
    {
        var whole = SizeOf(words, face, size);
        dc.DrawText(Text(words, face, size, color), new Point(centre.X - (whole.Width / 2), centre.Y - (whole.Height / 2)));
    }

    public static void Glyph(DrawingContext dc, char glyph, double size, Color color, Point centre)
    {
        var text = Text(glyph.ToString(), Icons, size, color);
        var cache = glyphCentres ??= new();
        if (!cache.TryGetValue((glyph, size), out var offset))
        {
            // The icon font's side bearings and baseline vary by glyph, not by the zoom of the canvas.
            var ink = text.BuildGeometry(default).Bounds;
            offset = ink.IsEmpty ? new Vector(text.Width / 2, text.Height / 2) : new Vector(ink.X + (ink.Width / 2), ink.Y + (ink.Height / 2));
            if (cache.Count >= CacheCap) cache.Clear();
            cache[(glyph, size)] = offset;
        }
        dc.DrawText(text, centre - offset);
    }

    /// One line of words from `x`, or up to it when `toLeft`, centred on `midY` and cut at `most`. Returns its width.
    public static double Words(DrawingContext dc, string words, Typeface face, double size, Color color, double x, double midY, double most, bool toLeft = false)
    {
        var place = SizeOf(words, face, size);
        bool cut = place.Width > most;
        var text = Text(words, face, size, color, cut ? most : 0);
        if (cut) place = new Size(text.Width, text.Height);
        dc.DrawText(text, new Point(toLeft ? x - place.Width : x, midY - (place.Height / 2)));
        return place.Width;
    }

    public static double PillWidth(string label, double maxWidth, bool lead)
    {
        double extra = (PillPad * 2) + (lead ? PillLead : 0), room = Math.Max(8, maxWidth - extra), width = SizeOf(label, Regular, PillTextSize).Width;
        if (width > room) width = Text(label, Regular, PillTextSize, OffWhite, room).Width;
        return Math.Ceiling(width) + extra;
    }

    /// Words on a small plate with its left edge at `x`, with a glyph or a dot before them when given. Returns its width.
    public static double Pill(DrawingContext dc, double x, double y, string label, Color bg, Color ink, double maxWidth = 220, char glyph = '\0', Color? dot = null)
    {
        bool lead = glyph != '\0' || dot is not null;
        double extra = (PillPad * 2) + (lead ? PillLead : 0);
        double width = PillWidth(label, maxWidth, lead), mid = y + (PillHeight / 2);
        dc.DrawRoundedRectangle(Fill(bg), null, new Rect(x, y, width, PillHeight), PillRadius, PillRadius);
        if (glyph != '\0') Glyph(dc, glyph, 11, ink, new Point(x + PillPad + 5, mid));
        else if (dot is { } d) dc.DrawEllipse(Fill(d), null, new Point(x + PillPad + 4, mid), 3, 3);
        Words(dc, label, Regular, PillTextSize, ink, x + PillPad + (lead ? PillLead : 0), mid, Math.Max(8, maxWidth - extra));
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
