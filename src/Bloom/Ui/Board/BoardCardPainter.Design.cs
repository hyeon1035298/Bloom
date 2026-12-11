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
        var vision = filter switch
        {
            ImageFilter.ValueL => VisionFilter.ValueL,
            ImageFilter.Protan => VisionFilter.Protanopia,
            ImageFilter.Deutan => VisionFilter.Deuteranopia,
            ImageFilter.Tritan => VisionFilter.Tritanopia,
            _ => VisionFilter.Normal,
        };
        dc.DrawImage(vision == VisionFilter.Normal ? source : Filtered(source, vision), at);
    }

    /// The picture seen through `vision`; the picture itself when its pixels can't be read.
    private ImageSource Filtered(ImageSource source, VisionFilter vision)
    {
        var made = filtered.GetValue(source, static _ => new Dictionary<VisionFilter, ImageSource>());
        if (made.TryGetValue(vision, out var hit)) return hit;
        var result = source;
        if (source is BitmapSource bitmap)
        {
            double scale = Math.Min(1.0, FilterMaxSide / (double)Math.Max(1, Math.Max(bitmap.PixelWidth, bitmap.PixelHeight)));
            if (ReadPixels(bitmap, scale) is { } p)
            {
                ColorVision.TransformPbgra32(p.Data, p.Data, p.Width, p.Height, p.Stride, vision);
                result = ToBitmap(p.Data, p.Width, p.Height, p.Stride);
            }
        }
        made[vision] = result;
        return result;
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
    private void DrawColorToken(in CardPaint p, Rect body)
    {
        var token = p.Item.ColorToken;
        if (token is null) return;
        // colours taken from a frame or a selection are shown as they are, not as one seed's scale
        if (token.SourceMode != ColorSourceMode.Seed && token.PaletteHex.Count > 0)
        {
            DrawPalette(p, body, token);
            return;
        }
        var dc = p.Dc;
        var first = token.PaletteHex.Count > 0 ? BoardPaintKit.Parse(token.PaletteHex[0], p.Colors.Accent) : p.Colors.Accent;
        var scale = ScaleOf(BoardPaintKit.Parse(token.SeedHex, first));
        double x = body.X + Pad, width = Math.Max(22, body.Width - (Pad * 2)), y = body.Y + 8;

        // the seed: a dot, where the colours came from, and its HEX
        dc.DrawEllipse(BoardPaintKit.Fill(scale.Seed), BoardPaintKit.Line(p.Colors.CardBorder, p.Px), new Point(x + 6, y + 9), 6, 6);
        string hex = ColorBook.Hex(scale.Seed);
        var code = BoardPaintKit.Text(hex, BoardPaintKit.Mono, 10.5, p.Tone.Ink);
        var chip = new Rect(x + width - code.Width - 14, y, code.Width + 14, BoardPaintKit.PillHeight);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(p.Tone.Chip), null, chip, 5, 5);
        BoardPaintKit.DrawMid(dc, code, chip.X + 7, y + 9);
        string from = SourceLabel(token.SourceMode);
        if (chip.X - x - 24 > 20)
            BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(from, BoardPaintKit.Medium, 11.5, p.Tone.Dim, chip.X - x - 24), x + 18, y + 9);
        y += 25;

        var stops = scale.Stops.Where(s => token.ScaleSteps.Contains(s.Step)).ToList();
        if (stops.Count == 0) stops = scale.Stops.ToList();
        double height = Math.Clamp(body.Bottom - y - 54, 14, 42);
        double cell = width / stops.Count;
        var strip = new Rect(x, y, width, height);
        dc.PushClip(new RectangleGeometry(strip, 7, 7));
        for (int i = 0; i < stops.Count; i++)
            dc.DrawRectangle(BoardPaintKit.Fill(stops[i].Color), null, new Rect(x + (i * cell), y, cell + p.Px, height));
        dc.Pop();
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(p.Colors.CardBorder, p.Px), strip, 7, 7);
        int seedAt = stops.FindIndex(s => s.Step == scale.SeedStep);
        if (seedAt >= 0)
            dc.DrawEllipse(BoardPaintKit.Fill(BoardPaintKit.InkOn(stops[seedAt].Color)), null, new Point(x + ((seedAt + 0.5) * cell), y + height - 7), 2.6, 2.6);
        y += height + 3;

        if (cell >= 17)
        {
            for (int i = 0; i < stops.Count; i++)
            {
                bool seed = i == seedAt;
                var label = BoardPaintKit.Text(stops[i].Step.ToString(CultureInfo.InvariantCulture), seed ? BoardPaintKit.Bold : BoardPaintKit.Regular, 9.5, seed ? p.Tone.Ink : p.Tone.Faint);
                BoardPaintKit.DrawCentered(dc, label, new Point(x + ((i + 0.5) * cell), y + 6));
            }
            y += 14;
        }
        y += 5;
        if (y + 22 <= body.Bottom) DrawContrastPair(p, token, scale, scale[100], scale[700], x, y, width);
    }

    private static string SourceLabel(ColorSourceMode mode) => mode switch
    {
        ColorSourceMode.Frame => Tr("프레임 팔레트", "From the frame"),
        ColorSourceMode.Selection => Tr("선택한 카드", "From the selection"),
        _ => Tr("시드 색", "Seed color"),
    };

    /// A palette of its own: where it came from, its colours side by side with their HEX when there is room, and the
    /// chosen pair (its lightest on its darkest until one is chosen).
    private static void DrawPalette(in CardPaint p, Rect body, BoardColorToken token)
    {
        var dc = p.Dc;
        var swatches = token.PaletteHex.Take(MaxSwatches).Select(h => BoardPaintKit.Parse(h, Colors.Gray)).ToList();
        double x = body.X + Pad, width = Math.Max(22, body.Width - (Pad * 2)), y = body.Y + 8;
        BoardPaintKit.DrawMid(dc, BoardPaintKit.Text(SourceLabel(token.SourceMode), BoardPaintKit.Medium, 11.5, p.Tone.Dim, width), x, y + 9);
        y += 25;

        double height = Math.Clamp(body.Bottom - y - 54, 14, 42);
        double cell = width / swatches.Count;
        var strip = new Rect(x, y, width, height);
        dc.PushClip(new RectangleGeometry(strip, 7, 7));
        for (int i = 0; i < swatches.Count; i++)
            dc.DrawRectangle(BoardPaintKit.Fill(swatches[i]), null, new Rect(x + (i * cell), y, cell + p.Px, height));
        dc.Pop();
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(p.Colors.CardBorder, p.Px), strip, 7, 7);
        y += height + 3;

        if (cell >= 44)
        {
            for (int i = 0; i < swatches.Count; i++)
                BoardPaintKit.DrawCentered(dc, BoardPaintKit.Text(ColorBook.Hex(swatches[i]), BoardPaintKit.Mono, 9.5, p.Tone.Faint), new Point(x + ((i + 0.5) * cell), y + 6));
            y += 14;
        }
        y += 5;
        if (y + 22 > body.Bottom) return;
        var byLight = swatches.OrderBy(c => Oklch.From(c).l).ToList();
        DrawContrastPair(p, token, null, byLight[^1], byLight[0], x, y, width);
    }

    /// The chosen text and ground pair (`textFallback` on `groundFallback` until one is chosen) with its APCA and WCAG
    /// contrast, and the pair's steps when both are on `scale`.
    private static void DrawContrastPair(in CardPaint p, BoardColorToken token, TonalScale? scale, Color textFallback, Color groundFallback, double x, double y, double width)
    {
        var dc = p.Dc;
        var fg = BoardPaintKit.Parse(token.SelectedPair?.FgHex, textFallback);
        var bg = ColorPair.Over(BoardPaintKit.Parse(token.SelectedPair?.BgHex, groundFallback), p.Tone.Bg);
        var sample = new Rect(x, y, 46, 24);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(bg), BoardPaintKit.Line(p.Colors.CardBorder, p.Px), sample, 6, 6);
        BoardPaintKit.DrawCentered(dc, BoardPaintKit.Text("가Aa", BoardPaintKit.Bold, 12.5, fg), new Point(x + 23, y + 12));

        var seen = ColorPair.Over(fg, bg);
        double ratio = ColorBook.Contrast(seen, bg);
        double lc = Math.Abs(ApcaContrast.ComputeLc(seen, bg));
        bool passes = ratio >= ContrastGrade.Aa;
        double mid = y + 12, at = sample.Right + 8, end = x + width;
        BoardPaintKit.Glyph(dc, passes ? '' : '', 11, passes ? p.Colors.Ok : p.Colors.Warn, new Point(at + 6, mid));
        at += 16;
        if (end - at < 20) return;
        var main = BoardPaintKit.Text($"Lc {Math.Round(lc)}  {ContrastGrade.Label(ratio)}", BoardPaintKit.Semi, 11.5, p.Tone.Ink, end - at);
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
        var small = BoardPaintKit.Text(wcag, BoardPaintKit.Regular, 11, p.Tone.Faint);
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
                DrawChip(p, Tr($"차이 {changed}%", $"{changed}% changed"), body.X + 8, body.Y + 8, false, body.Width - 16);
            }
            else DrawPlaceholder(p, body, '', Tr("차이를 볼 이미지 두 장 필요", "Two images needed for the difference"));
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
        DrawChip(p, "Before", body.X + 8, body.Bottom - BoardPaintKit.PillHeight - 8, false, body.Width / 2);
        DrawChip(p, "After", body.Right - 8, body.Bottom - BoardPaintKit.PillHeight - 8, true, body.Width / 2);
    }

    private static void DrawSide(in CardPaint p, ImageSource? source, Rect picture, Rect clip)
    {
        if (clip.Width <= 0) return;
        p.Dc.PushClip(new RectangleGeometry(clip));
        if (source is not null) p.Dc.DrawImage(source, picture);
        else DrawPlaceholder(p, clip, '', Tr("이미지 없음", "No image"));
        p.Dc.Pop();
    }

    /// A dark label that reads over any picture; `x` is its right edge when `alignRight`.
    private static void DrawChip(in CardPaint p, string words, double x, double y, bool alignRight, double maxWidth)
    {
        if (alignRight) x -= BoardPaintKit.PillWidth(words, maxWidth, false);
        BoardPaintKit.Pill(p.Dc, x, y, words, BoardPaintKit.Alpha(BoardPaintKit.NearBlack, 0xE0), BoardPaintKit.OffWhite, maxWidth);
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
