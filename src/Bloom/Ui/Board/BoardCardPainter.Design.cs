using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The design cards: colour token, A/B compare and type specimen, and the view filters of image cards. Pixel work
/// (filters, difference) is done once per decoded picture and kept as long as that picture is.
internal sealed partial class BoardCardPainter
{
    private const int FilterMaxSide = 2048;
    private const int DiffMaxWidth = 1024;
    private const int MaxSpacedElements = 240;
    private const int MaxSwatches = 24;

    /// Characters a family name never has; with them WPF would read the name as a place to load a font from.
    private static readonly SearchValues<char> FontPathChars = SearchValues.Create("/\\#:");

    private readonly ConditionalWeakTable<ImageSource, Dictionary<VisionFilter, ImageSource>> filtered = new();
    private readonly ConditionalWeakTable<ImageSource, ConditionalWeakTable<ImageSource, DiffView>> diffs = new();
    private readonly Dictionary<Color, TonalScale> scales = new();
    private readonly Dictionary<string, FontFamily> families = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Family, string Sample), int> missing = new();

    // ── image filters ───────────────────────────────────────────────────────────────────────────
    private void DrawFiltered(DrawingContext dc, ImageSource source, Rect at, ImageFilter filter)
    {
        if (filter is ImageFilter.FlipH or ImageFilter.FlipV)
        {
            double sx = filter == ImageFilter.FlipH ? -1 : 1;
            double sy = filter == ImageFilter.FlipV ? -1 : 1;
            dc.PushTransform(new ScaleTransform(sx, sy, at.X + (at.Width / 2), at.Y + (at.Height / 2)));
            dc.DrawImage(source, at);
            dc.Pop();
            return;
        }
        var vision = VisionOf(filter);
        dc.DrawImage(vision == VisionFilter.Normal ? source : Filtered(source, vision), at);
    }

    private static VisionFilter VisionOf(ImageFilter filter) => filter switch
    {
        ImageFilter.ValueL => VisionFilter.ValueL,
        ImageFilter.Protan => VisionFilter.Protanopia,
        ImageFilter.Deutan => VisionFilter.Deuteranopia,
        ImageFilter.Tritan => VisionFilter.Tritanopia,
        _ => VisionFilter.Normal,
    };

    /// `picture` in the colours the filter gives it (a turned one is turned by who draws it), made anew each time.
    internal static BitmapSource Through(BitmapSource picture, ImageFilter filter)
    {
        var vision = VisionOf(filter);
        return vision == VisionFilter.Normal ? picture : Seen(picture, vision) ?? picture;
    }

    /// The picture seen through `vision`; the picture itself when its pixels can't be read.
    private ImageSource Filtered(ImageSource source, VisionFilter vision)
    {
        var made = filtered.GetValue(source, static _ => new Dictionary<VisionFilter, ImageSource>());
        if (made.TryGetValue(vision, out var hit)) return hit;
        var result = (source is BitmapSource bitmap ? Seen(bitmap, vision) : null) ?? source;
        made[vision] = result;
        return result;
    }

    /// The picture's pixels seen through `vision`; null when they can't be read.
    private static BitmapSource? Seen(BitmapSource bitmap, VisionFilter vision)
    {
        double scale = Math.Min(1.0, FilterMaxSide / (double)Math.Max(1, Math.Max(bitmap.PixelWidth, bitmap.PixelHeight)));
        if (ReadPixels(bitmap, scale) is not { } p) return null;
        ColorVision.TransformPbgra32(p.Data, p.Data, p.Width, p.Height, p.Stride, vision);
        return ToBitmap(p.Data, p.Width, p.Height, p.Stride);
    }

    private static Pixels? ReadPixels(BitmapSource source, double scale)
    {
        if (source.PixelWidth <= 0 || source.PixelHeight <= 0) return null;
        try
        {
            BitmapSource s = source;
            if (scale < 0.999) s = new TransformedBitmap(s, new ScaleTransform(scale, scale));
            if (s.Format != PixelFormats.Pbgra32) s = new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            int width = s.PixelWidth, height = s.PixelHeight, stride = checked(width * 4);
            var data = new byte[checked(stride * height)];
            s.CopyPixels(data, stride, 0);
            return new Pixels(data, width, height, stride);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException or OverflowException or COMException)
        {
            return null;
        }
    }

    private static BitmapSource ToBitmap(byte[] data, int width, int height, int stride)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, data, stride);
        bitmap.Freeze();
        return bitmap;
    }

    // ── colour token ────────────────────────────────────────────────────────────────────────────
    /// The colours as one band with a label under each as far as they fit, and the contrast pair under them where the
    /// band stays tall enough: a seed's steps, or the colours taken from a frame or a selection as they are.
    private void DrawColorToken(in CardPaint p, Rect body)
    {
        if (p.Item.ColorToken is not { } token) return;
        double y;
        if (SeedOf(p.Item, p.Colors) is { } seed)
        {
            var scale = ScaleOf(seed);
            var stops = scale.Stops.Where(s => token.ScaleSteps.Contains(s.Step)).ToList();
            if (stops.Count == 0) stops = scale.Stops.ToList();
            int seedAt = stops.FindIndex(s => s.Step == scale.SeedStep);
            y = DrawBand(p, body, stops.ConvertAll(s => s.Color), stops.ConvertAll(s => s.Step.ToString(CultureInfo.InvariantCulture)), BoardPaintKit.Regular, seedAt);
            if (y > 0) DrawContrastPair(p, token, scale, scale[100], scale[700], body.X + Pad, y, body.Width - (Pad * 2));
            return;
        }
        var colours = token.PaletteHex.Take(MaxSwatches).Select(h => BoardPaintKit.Parse(h, Colors.Gray)).ToList();
        y = DrawBand(p, body, colours, colours.ConvertAll(c => ColorBook.Hex(c)), BoardPaintKit.Mono, -1);
        if (y <= 0) return;
        // the lightest on the darkest until a pair is chosen
        var byLight = colours.OrderBy(c => Oklch.From(c).l).ToList();
        DrawContrastPair(p, token, null, byLight[^1], byLight[0], body.X + Pad, y, body.Width - (Pad * 2));
    }

    /// The colour a card's scale is made from; null for a card of another kind and for colours that are shown as they are.
    private static Color? SeedOf(BoardItem item, BoardCanvasColors colors)
    {
        if (item.ColorToken is not { } token || (token.SourceMode != ColorSourceMode.Seed && token.PaletteHex.Count > 0)) return null;
        var first = token.PaletteHex.Count > 0 ? BoardPaintKit.Parse(token.PaletteHex[0], colors.Accent) : colors.Accent;
        return BoardPaintKit.Parse(token.SeedHex, first);
    }

    /// The band and its labels; `marked` is the colour with a dot (none: -1). Returns where the contrast pair goes, 0 when
    /// it has no room.
    private static double DrawBand(in CardPaint p, Rect body, List<Color> colours, List<string> labels, Typeface face, int marked)
    {
        const double Top = 4, Foot = 12, LabelRow = 27, PairRow = 34, LabelSize = 12, LabelGap = 3;
        const double BandWithPair = 40, BandWithLabels = 24, Least = 14;
        double x = body.X + Pad, width = Math.Max(22, body.Width - (Pad * 2)), room = body.Height - Top - Foot;
        double cell = width / colours.Count;
        Color dim = p.Tone.Dim;
        double widest = labels.Max(l => BoardPaintKit.SizeOf(l, face, LabelSize).Width);
        if (widest + LabelGap > cell && labels[0].StartsWith('#'))
        {
            // the narrower letters, without the sign
            (face, labels) = (BoardPaintKit.Regular, labels.ConvertAll(l => l[1..]));
            widest = labels.Max(l => BoardPaintKit.SizeOf(l, face, LabelSize).Width);
        }
        bool labelled = widest + LabelGap <= cell && room - LabelRow >= BandWithLabels;
        double rest = room - (labelled ? LabelRow : 0);
        bool paired = rest - PairRow >= BandWithPair;
        var band = new Rect(x, body.Y + Top, width, Math.Max(Least, rest - (paired ? PairRow : 0)));

        var dc = p.Dc;
        const double round = BoardCardFace.PictureRadius;
        dc.PushClip(new RectangleGeometry(band, round, round));
        for (int i = 0; i < colours.Count; i++)
            dc.DrawRectangle(BoardPaintKit.Fill(colours[i]), null, new Rect(x + (i * cell), band.Y, cell + p.Px, band.Height));
        dc.Pop();
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(p.Colors.CardBorder, p.Px), band, round, round);
        if (marked >= 0)
            dc.DrawEllipse(BoardPaintKit.Fill(BoardPaintKit.InkOn(colours[marked])), null, new Point(x + ((marked + 0.5) * cell), band.Bottom - Math.Min(11, band.Height / 2)), 3, 3);
        if (labelled)
        {
            for (int i = 0; i < labels.Count; i++)
                BoardPaintKit.Centered(dc, labels[i], i == marked ? BoardPaintKit.Semi : face, LabelSize, i == marked ? p.Tone.Ink : dim, new Point(x + ((i + 0.5) * cell), band.Bottom + (LabelRow / 2) + 2));
        }
        return paired ? band.Bottom + (labelled ? LabelRow : 0) + PairRow - PairTall : 0;
    }

    /// The contrast pair's height.
    private const double PairTall = 24;

    /// The chosen text and ground pair (`textFallback` on `groundFallback` until one is chosen) with its APCA and WCAG
    /// contrast, and the pair's steps when both are on `scale`.
    private static void DrawContrastPair(in CardPaint p, BoardColorToken token, TonalScale? scale, Color textFallback, Color groundFallback, double x, double y, double width)
    {
        var dc = p.Dc;
        var fg = BoardPaintKit.Parse(token.SelectedPair?.FgHex, textFallback);
        var bg = ColorPair.Over(BoardPaintKit.Parse(token.SelectedPair?.BgHex, groundFallback), p.Tone.Bg);
        var sample = new Rect(x, y, 46, PairTall);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), BoardPaintKit.Line(p.Colors.CardBorder, p.Px), sample, 6, 6);
        BoardPaintKit.Centered(dc, "가Aa", BoardPaintKit.Bold, 12.5, fg, new Point(x + 23, y + 12));

        var seen = ColorPair.Over(fg, bg);
        double ratio = ColorBook.Contrast(seen, bg);
        double lc = Math.Abs(ApcaContrast.ComputeLc(seen, bg));
        bool passes = ratio >= ContrastGrade.Aa;
        double mid = y + 12, at = sample.Right + 8, end = x + width;
        BoardPaintKit.Glyph(dc, passes ? '' : '', 11, passes ? p.Colors.Ok : p.Colors.Warn, new Point(at + 6, mid));
        at += 16;
        if (end - at < 20) return;
        var main = BoardPaintKit.Text($"Lc {Math.Round(lc)}  {ContrastGrade.Label(ratio)}", BoardPaintKit.Semi, 12, p.Tone.Ink, end - at);
        BoardPaintKit.DrawMid(dc, main, at, mid);
        at += main.Width + 8;

        string? steps = scale is not null && StepOf(scale, fg) is { } f && StepOf(scale, bg) is { } b ? $"{f} / {b}" : null;
        if (steps is not null)
        {
            double pill = BoardPaintKit.PillWidth(steps, 90, false);
            if (end - at >= pill)
            {
                BoardPaintKit.Pill(dc, end - pill, mid - (BoardPaintKit.PillHeight / 2), steps, p.Tone.Chip, p.Tone.Dim, 90);
                end -= pill + 8;
            }
        }
        // cut, not rounded, so a ratio never reads as a bound it does not reach
        string wcag = "WCAG " + (Math.Floor(ratio * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + ":1";
        var small = BoardPaintKit.Text(wcag, BoardPaintKit.Regular, 12, p.Tone.Faint);
        if (end - at >= small.Width) BoardPaintKit.DrawMid(dc, small, at, mid);
    }

    private static int? StepOf(TonalScale scale, Color colour)
    {
        foreach (var stop in scale.Stops)
            if (stop.Color.R == colour.R && stop.Color.G == colour.G && stop.Color.B == colour.B) return stop.Step;
        return null;
    }

    private TonalScale ScaleOf(Color seed)
    {
        if (scales.TryGetValue(seed, out var hit)) return hit;
        if (scales.Count >= 64) scales.Clear();
        return scales[seed] = TonalScale.FromSeed(seed);
    }

    // ── compare ─────────────────────────────────────────────────────────────────────────────────
    /// The pictures fill the whole body, so the split line is at X + W × SplitRatio of the card (what a drag sets).
    private void DrawCompare(in CardPaint p, Rect body)
    {
        var compare = p.Item.Compare;
        if (compare is null) return;
        var dc = p.Dc;
        dc.DrawRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, body);
        var before = Load(p, compare.AssetHashA, compare.ExtensionA, body.Width);
        var after = Load(p, compare.AssetHashB, compare.ExtensionB, body.Width);

        if (compare.Mode == CompareMode.Diff)
        {
            if (before is BitmapSource a && after is BitmapSource b && DiffOf(a, b, p.Colors.Accent) is { } diff)
            {
                dc.DrawImage(diff.Image, BoardPaintKit.Fit(diff.Image, body));
                string changed = diff.Percent.ToString("0.0", CultureInfo.InvariantCulture);
                DrawPlate(p, Tr($"차이 {changed}%", $"{changed}% changed"), body.X + 8, body.Y + 8, false, body.Width - 16);
            }
            else DrawPlaceholder(p, body, '', Tr("이미지를 두 장 넣으세요", "Add two images"));
            return;
        }

        double ratio = double.IsNaN(compare.SplitRatio) ? 0.5 : Math.Clamp(compare.SplitRatio, 0, 1);
        double split = body.X + (body.Width * ratio);
        var shape = before ?? after;
        var picture = shape is null ? body : BoardPaintKit.Fit(shape, body);
        DrawSide(p, before, picture, new Rect(body.X, body.Y, Math.Max(0, split - body.X), body.Height));
        DrawSide(p, after, picture, new Rect(split, body.Y, Math.Max(0, body.Right - split), body.Height));

        dc.DrawRectangle(BoardPaintKit.Fill(BoardPaintKit.Alpha(BoardPaintKit.NearBlack, 0x50)), null, new Rect(split - (2 * p.Px), body.Y, 4 * p.Px, body.Height));
        dc.DrawRectangle(BoardPaintKit.Fill(BoardPaintKit.OffWhite), null, new Rect(split - p.Px, body.Y, 2 * p.Px, body.Height));
        var knob = new Point(split, body.Y + (body.Height / 2));
        double r = 11 * p.Px;
        dc.DrawEllipse(BoardPaintKit.Fill(BoardPaintKit.OffWhite), BoardPaintKit.Line(BoardPaintKit.Alpha(BoardPaintKit.NearBlack, 0x60), p.Px), knob, r, r);
        var chevron = BoardPaintKit.Line(BoardPaintKit.NearBlack, 1.5 * p.Px);
        for (int side = -1; side <= 1; side += 2)
        {
            var tip = new Point(knob.X + (side * 6 * p.Px), knob.Y);
            dc.DrawLine(chevron, new Point(knob.X + (side * 2.5 * p.Px), knob.Y - (3.5 * p.Px)), tip);
            dc.DrawLine(chevron, tip, new Point(knob.X + (side * 2.5 * p.Px), knob.Y + (3.5 * p.Px)));
        }

        if (body.Height < 34) return;
        DrawPlate(p, "A", body.X + 8, body.Bottom - BoardPaintKit.PillHeight - 8, false, body.Width / 2);
        DrawPlate(p, "B", body.Right - 8, body.Bottom - BoardPaintKit.PillHeight - 8, true, body.Width / 2);
    }

    private static void DrawSide(in CardPaint p, ImageSource? source, Rect picture, Rect clip)
    {
        if (clip.Width <= 0) return;
        p.Dc.PushClip(new RectangleGeometry(clip));
        if (source is not null) p.Dc.DrawImage(source, picture);
        else DrawPlaceholder(p, clip, '', Tr("이미지 없음", "No image"));
        p.Dc.Pop();
    }

    private DiffView? DiffOf(BitmapSource a, BitmapSource b, Color highlight)
    {
        var withA = diffs.GetValue(a, static _ => new ConditionalWeakTable<ImageSource, DiffView>());
        if (withA.TryGetValue(b, out var hit) && hit.Highlight == highlight) return hit;

        // both at one width, whatever size each was decoded at
        int target = Math.Min(DiffMaxWidth, Math.Min(a.PixelWidth, b.PixelWidth));
        if (target <= 0) return null;
        if (ReadPixels(a, target / (double)a.PixelWidth) is not { } pa || ReadPixels(b, target / (double)b.PixelWidth) is not { } pb) return null;
        // a pixel of rounding between the two is not a difference
        int wa = pa.Width, wb = pb.Width, ha = pa.Height, hb = pb.Height;
        if (Math.Abs(wa - wb) <= 2) wa = wb = Math.Min(wa, wb);
        if (Math.Abs(ha - hb) <= 2) ha = hb = Math.Min(ha, hb);
        int width = Math.Max(wa, wb), height = Math.Max(ha, hb), stride = width * 4;
        var output = new byte[stride * height];
        var result = PixelDiff.ComputeDiff(pa.Data, wa, ha, pa.Stride, pb.Data, wb, hb, pb.Stride, output, stride, highlight, 4, premultiplied: true);
        var view = new DiffView(ToBitmap(output, width, height, stride), result.ChangedPercent, highlight);
        withA.AddOrUpdate(b, view);
        return view;
    }

    // ── type specimen ───────────────────────────────────────────────────────────────────────────
    private void DrawTypo(in CardPaint p, Rect body)
    {
        var typo = p.Item.Typo;
        if (typo is null) return;
        var family = FamilyOf(typo, p.BoardDir);
        string sample = string.IsNullOrWhiteSpace(typo.SampleText) ? "빛이 머무는 자리 Aa 123" : typo.SampleText;
        if (sample.Length > 500) sample = sample[..500];
        double x = body.X + Pad, width = Math.Max(8, body.Width - (Pad * 2));
        bool chips = body.Height > 52;
        var area = new Rect(x, body.Y + 8, width, Math.Max(8, body.Height - 14 - (chips ? BoardPaintKit.PillHeight + 8 : 0)));

        double lineHeight = double.IsFinite(typo.LineHeight) && typo.LineHeight > 0 ? Math.Clamp(typo.LineHeight, 0.6, 4) : 1.4;
        double wanted = double.IsFinite(typo.FontSize) && typo.FontSize > 0 ? Math.Clamp(typo.FontSize, 6, 400) : 32;
        double size = Math.Max(6, Math.Min(wanted, area.Height / lineHeight));
        double spacing = double.IsFinite(typo.LetterSpacing) ? Math.Clamp(typo.LetterSpacing, -20, 60) * (size / wanted) : 0;
        var face = BoardPaintKit.Face(family, FontWeights.SemiBold);
        p.Dc.PushClip(new RectangleGeometry(area));
        if (Math.Abs(spacing) < 0.01)
        {
            var text = BoardPaintKit.Text(sample, face, size, p.Tone.Ink, width, 100);
            text.LineHeight = size * lineHeight;
            text.MaxTextHeight = Math.Max(size * lineHeight, area.Height);
            p.Dc.DrawText(text, new Point(area.X, area.Y));
        }
        else DrawSpaced(p, sample, face, size, size * lineHeight, spacing, area);
        p.Dc.Pop();

        if (!chips) return;
        var c = CultureInfo.InvariantCulture;
        double at = x, y = body.Bottom - BoardPaintKit.PillHeight - 8, end = x + width;
        at = Chip(p, $"{wanted.ToString("0.#", c)}px / {lineHeight.ToString("0.##", c)}", at, y, end);
        string track = typo.LetterSpacing.ToString("0.##", c);
        at = Chip(p, Tr($"자간 {track}px", $"Tracking {track}px"), at, y, end);
        at = Chip(p, string.IsNullOrWhiteSpace(typo.FontFamily) ? NameOf(family) : typo.FontFamily, at, y, end);
        int absent = MissingGlyphs(face, family.Source, sample);
        if (absent > 0) Chip(p, Tr($"빠진 글자 {absent}개", $"{absent} missing glyphs"), at, y, end);
    }

    /// The family's own name: a font file's source is "path#Name", and the path stays off the card.
    private static string NameOf(FontFamily family)
    {
        string first = family.Source.Split(',')[0];
        return first[(first.LastIndexOf('#') + 1)..];
    }

    /// One metric chip at `x` when it fits before `end`; returns where the next one starts.
    private static double Chip(in CardPaint p, string words, double x, double y, double end)
    {
        double width = BoardPaintKit.PillWidth(words, 160, false);
        if (x + width > end) return x;
        BoardPaintKit.Pill(p.Dc, x, y, words, p.Tone.Chip, p.Tone.Dim, 160);
        return x + width + 6;
    }

    /// FormattedText has no letter spacing, so a tracked specimen is set a character at a time, wrapping where it must.
    private static void DrawSpaced(in CardPaint p, string sample, Typeface face, double size, double lineHeight, double spacing, Rect area)
    {
        var elements = StringInfo.GetTextElementEnumerator(sample);
        double x = area.X, y = area.Y;
        for (int n = 0; n < MaxSpacedElements && elements.MoveNext(); n++)
        {
            string element = elements.GetTextElement();
            if (element is "\n" or "\r\n")
            {
                x = area.X;
                y += lineHeight;
                continue;
            }
            var glyph = BoardPaintKit.Text(element, face, size, p.Tone.Ink);
            double advance = glyph.WidthIncludingTrailingWhitespace;
            if (x + advance > area.Right && x > area.X)
            {
                x = area.X;
                y += lineHeight;
            }
            if (y >= area.Bottom) break;
            p.Dc.DrawText(glyph, new Point(x, y + ((lineHeight - glyph.Height) / 2)));
            x += advance + spacing;
        }
    }

    /// The font file kept in the board's assets, else the installed family by name, else Bloom's own.
    private FontFamily FamilyOf(BoardTypo typo, string boardDir)
    {
        if (typo.AssetHash is { } hash && BoardAssets.IsSha256(hash))
        {
            string path = BoardAssets.AssetPath(boardDir, hash, typo.AssetExtension ?? "ttf");
            if (families.TryGetValue(path, out var loaded)) return loaded;
            if (!File.Exists(path)) return Theme.Sans; // not arrived yet: looked for again on the next draw
            return families[path] = LoadFontFile(path) ?? Theme.Sans;
        }
        string? name = typo.FontFamily;
        if (string.IsNullOrWhiteSpace(name) || name.AsSpan().ContainsAny(FontPathChars)) return Theme.Sans;
        if (families.TryGetValue(name, out var hit)) return hit;
        return families[name] = new FontFamily(name + ", " + Theme.Sans.Source);
    }

    private static FontFamily? LoadFontFile(string path)
    {
        try
        {
            return Fonts.GetFontFamilies(new Uri(path)).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FileFormatException or UriFormatException)
        {
            return null;
        }
    }

    private int MissingGlyphs(Typeface face, string family, string sample)
    {
        if (missing.TryGetValue((family, sample), out int hit)) return hit;
        int count = face.TryGetGlyphTypeface(out var glyphs) ? TypoInspect.MissingCharacters(glyphs, sample).Count : 0;
        if (missing.Count >= 128) missing.Clear();
        return missing[(family, sample)] = count;
    }

    private readonly record struct Pixels(byte[] Data, int Width, int Height, int Stride);

    private sealed record DiffView(ImageSource Image, double Percent, Color Highlight);
}
