using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Ocr;

/// 제자리 번역's blocks: the OCR's lines grouped into paragraphs (so a sentence is translated whole, not cut where the
/// screen wrapped it), and each block's colours taken from the grabbed pixels, so the cover looks like the screen it lies
/// on rather than a white box.
internal static class CoverBlocks
{
    /// The most room between two lines of one block, in line heights (an OCR line box is about the letters' height, and
    /// text set 1.3–1.7 lines apart leaves a third to two thirds of one between them; a title over its text or a new
    /// paragraph leaves more).
    private const double MaxGap = 0.8;

    /// Lines of one block are about one size: a title over its text is a block of its own, with its own size.
    private const double MaxHeightRatio = 1.35;

    /// Lines this much apart in size (box heights) join only when no more than TitleGap line heights apart.
    private const double SizeStep = 1.2, TitleGap = 0.4;

    /// A line goes on a block whose left edge is within this many line heights of its own, or that it overlaps.
    private const double EdgeSlack = 1.5;

    /// A cover reaches this far past its lines (a share of the line height, at least MinPad px), so their edges and
    /// smoothing are hidden too.
    private const double PadShare = 0.15;

    private const int MinPad = 2;

    /// The ring the background is taken from: this many px just outside the cover.
    private const int Ring = 2;

    /// Bits dropped from each channel when colours are counted: near colours (smoothing, a soft gradient) count as one.
    private const int Coarse = 4;

    /// The text colour is the one farthest from the background among those that fill at least this share of the lines'
    /// pixels (a stray dot of another colour is not the text).
    private const double MinInkShare = 0.005;

    /// Text and background closer than this (RGB distance) can't be read: then dark or light ink by the background.
    private const double MinContrast = 64;

    private static readonly Color DarkInk = Color.FromRgb(0x1B, 0x1B, 0x1F);

    /// The blocks of a reading with their colours: `lines` in the OCR picture's pixels (`scale` times the area's), `bgra`
    /// the area's own pixels, `width` × `height`.
    public static List<CoverBlock> Make(IReadOnlyList<OcrLine> lines, double scale, byte[] bgra, int width, int height) =>
        Group(lines, scale).Select(b => Colour(b, bgra, width, height)).ToList();

    /// The lines as blocks, top to bottom, in the area's pixels: a line joins the nearest block above it whose last line is
    /// about its size, no more than MaxGap lines up, and lined up with it (left edges near, or overlapping).
    public static List<CoverBlock> Group(IReadOnlyList<OcrLine> lines, double scale)
    {
        if (scale <= 0) scale = 1;
        var boxes = lines
            .Where(l => l.Width > 0 && l.Height > 0 && l.Text.Trim().Length > 0)
            .Select(l => (box: new Rect(l.X / scale, l.Y / scale, l.Width / scale, l.Height / scale), text: l.Text.Trim()))
            .OrderBy(b => b.box.Top)
            .ThenBy(b => b.box.Left)
            .ToList();
        var groups = new List<List<(Rect box, string text)>>();
        foreach (var line in boxes)
        {
            List<(Rect box, string text)>? into = null;
            double nearest = double.MaxValue;
            foreach (var g in groups)
            {
                var last = g[^1].box;
                double h = Math.Max(last.Height, line.box.Height), small = Math.Min(last.Height, line.box.Height);
                if (h / small > MaxHeightRatio) continue;
                double gap = line.box.Top - last.Bottom;
                // a title a little larger than its text and set apart from it (the boxes hide some of the size: a 20 px
                // title over 14 px text was 27 over 21) is a block of its own; lines of one paragraph sit closer
                if (h / small > SizeStep && gap > TitleGap * small) continue;
                if (line.box.Top < last.Top + last.Height / 2 || gap > MaxGap * h) continue; // on the same row, or too far below
                var all = Union(g);
                bool lined = Math.Abs(line.box.Left - all.Left) <= EdgeSlack * h || (line.box.Left < all.Right && line.box.Right > all.Left);
                if (!lined || gap >= nearest) continue;
                into = g;
                nearest = gap;
            }
            if (into is null) groups.Add(new() { line });
            else into.Add(line);
        }
        return groups.Select(g =>
        {
            var heights = g.Select(l => l.box.Height).OrderBy(x => x).ToList();
            return new CoverBlock(Union(g), Join(g.Select(l => l.text)), heights[heights.Count / 2]);
        }).ToList();
    }

    private static Rect Union(List<(Rect box, string text)> g)
    {
        var r = g[0].box;
        foreach (var (box, _) in g) r.Union(box);
        return r;
    }

    /// Lines into one text: with a space between them, but none where Japanese or Chinese runs on (they use no spaces).
    public static string Join(IEnumerable<string> lines)
    {
        var sb = new StringBuilder();
        foreach (string l in lines)
        {
            if (l.Length == 0) continue;
            if (sb.Length > 0 && !RunsOn(sb[^1]) && !RunsOn(l[0])) sb.Append(' ');
            sb.Append(l);
        }
        return sb.ToString();
    }

    // CJK punctuation and kana, the CJK ideographs, the full-width forms
    private static bool RunsOn(char c) => c is >= '　' and <= 'ヿ' or >= '一' and <= '鿿' or >= '＀' and <= '￯';

    /// What a block's cover fills, in the area's pixels: its lines and a little round them, inside the area.
    public static Int32Rect Cover(CoverBlock b, int width, int height)
    {
        double pad = Math.Max(MinPad, b.LineHeight * PadShare);
        int x0 = Math.Max(0, (int)Math.Floor(b.Box.Left - pad)), y0 = Math.Max(0, (int)Math.Floor(b.Box.Top - pad));
        int x1 = Math.Min(width, (int)Math.Ceiling(b.Box.Right + pad)), y1 = Math.Min(height, (int)Math.Ceiling(b.Box.Bottom + pad));
        return new Int32Rect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// The blocks (indices into `blocks`) whose covers lie on pixels that differ between `before` and `now` (the area's
    /// pixels, `width` × `height`, each at least that long): what a cover hides there may have changed, while the rest of
    /// the area changing (a clock, a hover, an animation beside the text) leaves the other covers right.
    public static HashSet<int> Touched(IReadOnlyList<CoverBlock> blocks, byte[] before, byte[] now, int width, int height)
    {
        var hit = new HashSet<int>();
        for (int i = 0; i < blocks.Count; i++)
        {
            var c = Cover(blocks[i], width, height);
            for (int y = c.Y; y < c.Y + c.Height; y++)
            {
                int at = (y * width + c.X) * 4, n = c.Width * 4;
                if (!before.AsSpan(at, n).SequenceEqual(now.AsSpan(at, n)))
                {
                    hit.Add(i);
                    break;
                }
            }
        }
        return hit;
    }

    /// The block with its colours from `bgra` (the area's pixels): the background is the most common colour in a thin
    /// ring just outside its cover (the cover's own edge when it reaches the area's), the text the colour inside its
    /// lines that is farthest from that background.
    public static CoverBlock Colour(CoverBlock b, byte[] bgra, int width, int height)
    {
        var c = Cover(b, width, height);
        var back = new Tally();
        int rx0 = Math.Max(0, c.X - Ring), ry0 = Math.Max(0, c.Y - Ring);
        int rx1 = Math.Min(width, c.X + c.Width + Ring), ry1 = Math.Min(height, c.Y + c.Height + Ring);
        for (int y = ry0; y < ry1; y++)
            for (int x = rx0; x < rx1; x++)
                if (x < c.X || x >= c.X + c.Width || y < c.Y || y >= c.Y + c.Height) back.Add(bgra, (y * width + x) * 4);
        if (back.Total == 0) // the cover fills the area: its own edge
            for (int y = c.Y; y < c.Y + c.Height; y++)
                for (int x = c.X; x < c.X + c.Width; x++)
                    if (x == c.X || y == c.Y || x == c.X + c.Width - 1 || y == c.Y + c.Height - 1) back.Add(bgra, (y * width + x) * 4);
        if (back.Total == 0) return b;
        var bg = back.Most();
        var ink = new Tally();
        int ix0 = Math.Max(0, (int)Math.Floor(b.Box.Left)), iy0 = Math.Max(0, (int)Math.Floor(b.Box.Top));
        int ix1 = Math.Min(width, (int)Math.Ceiling(b.Box.Right)), iy1 = Math.Min(height, (int)Math.Ceiling(b.Box.Bottom));
        for (int y = iy0; y < iy1; y++)
            for (int x = ix0; x < ix1; x++) ink.Add(bgra, (y * width + x) * 4);
        var fg = ink.Farthest(bg, MinInkShare);
        if (fg is not { } f || Distance(f, bg) < MinContrast) fg = Luma(bg) > 0.5 ? DarkInk : Palette.OffWhite;
        return b with { Back = bg, Fore = fg.Value };
    }

    public static double Distance(Color a, Color b)
    {
        int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    private static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    /// Colours counted in coarse buckets, each bucket's colour the mean of the pixels in it.
    private sealed class Tally
    {
        private readonly Dictionary<int, (int n, long b, long g, long r)> buckets = new();

        public int Total { get; private set; }

        public void Add(byte[] bgra, int i)
        {
            byte b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            int key = ((r >> Coarse) << 16) | ((g >> Coarse) << 8) | (b >> Coarse);
            buckets.TryGetValue(key, out var v);
            buckets[key] = (v.n + 1, v.b + b, v.g + g, v.r + r);
            Total++;
        }

        public Color Most() => Mean(buckets.Values.MaxBy(v => v.n));

        public Color? Farthest(Color from, double minShare)
        {
            int least = Math.Max(2, (int)(Total * minShare));
            Color? best = null;
            double far = -1;
            foreach (var v in buckets.Values)
            {
                if (v.n < least) continue;
                var c = Mean(v);
                double d = Distance(c, from);
                if (d > far)
                {
                    far = d;
                    best = c;
                }
            }
            return best;
        }

        private static Color Mean((int n, long b, long g, long r) v) => Color.FromRgb((byte)(v.r / v.n), (byte)(v.g / v.n), (byte)(v.b / v.n));
    }
}
