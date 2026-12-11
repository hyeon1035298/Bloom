using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Bloom.Core;

/// One colour of a palette and how much of the picture it covers (0–1 of the opaque points looked at).
internal readonly record struct PaletteColor(Color Color, double Share);

/// A palette made from a picture's pixels on this PC (no AI, no network); the same picture always gives the same one.
/// The picture is looked at on about 16k points (Sample; those under half opaque skipped) and grouped as extcolors
/// does: its exact colours are counted and, the most frequent first, each colour still standing takes in every less
/// frequent one within a tolerance (CIE76 ΔE in CIE L*a*b*), its count growing and its colour staying the exact one of
/// the picture, never a blend. One fixed tolerance either melts a painting's colours into one or keeps a flat picture's
/// anti-aliasing apart, so it starts at Start and steps down (× Step, not under Floor) until `count` colours each hold
/// Meaningful of the picture and the largest took in at most Swallow of it from other colours. The palette is the
/// largest colours left; specks (under 0.1 %) are no colour.
internal static class PaletteExtract
{
    public const int DefaultCount = 5, MinCount = 3, MaxCount = 10;

    /// The tolerance (CIE76 ΔE) a palette starts at, and the least it steps down to: at Floor anti-aliasing and the
    /// grain of a flat picture still merge into the colour beside them (two just-distinguishable colours are about 2.3
    /// apart), so a picture of three flat colours gives three.
    public const double Start = 32, Floor = 6;

    /// Each try's tolerance is Step of the last. Meaningful: the share a colour needs to count towards `count`.
    /// Swallow: the most of the picture the largest colour may take in from others; past it a painting's many close
    /// colours have been melted into one.
    private const double Step = 0.85, Meaningful = 0.003, Swallow = 0.80, Speck = 0.001;

    /// Points at least this opaque are the picture; with none, any that is not wholly transparent counts.
    private const uint Opaque = 128;

    /// Past this many exact colours they are binned (6 bits a channel), each bin standing as its most frequent exact
    /// colour with the whole bin's count: the merge costs the colours times those kept, and the grid's rounding can
    /// give a little more than MaxPoints points.
    private const int BinFrom = 16384;

    /// Sampling: about MaxPoints points, one per step × step cell. Each band of cells is read on one row (a picture
    /// read a row at a time decodes no more rows than bands) and each point sits at its own offset in its cell, both
    /// from the R2 sequence (the plastic constant's powers), so a 1 px line is neither missed in every band nor hit in
    /// every one as a fixed grid does, and its share stays near its true one however the picture is shifted. The
    /// sequence is kept in 32-bit fixed point (1/g and 1/g² for the plastic constant g, times 2³², and a half to
    /// start), so each offset is exact integer arithmetic.
    private const int MaxPoints = 128 * 128;
    private const uint R2Across = 0xC13FA9A9, R2Down = 0x91E10DA6, R2Start = 0x80000000;

    /// Each 0–255 sRGB level's linear value, for Lab.
    private static readonly double[] Linear = MakeLinear();

    /// The palette of `width` × `height` straight (not premultiplied) BGRA pixels: up to `count` colours (kept to 3–10),
    /// fewer when the picture has fewer, the largest share first; none for an empty picture.
    public static List<PaletteColor> From(ReadOnlySpan<byte> bgra, int width, int height, int count = DefaultCount) => Of(Sample(bgra, width, height), count);

    /// The points of a picture a palette is made of (BGRA, one after another): one in each step × step cell, `step` the
    /// least that keeps them to about 16k, the cells of a band all read from one row. A palette made again with another
    /// count needs only these.
    public static byte[] Sample(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (width < 0 || height < 0 || bgra.Length < (long)width * height * 4)
            throw new ArgumentException($"{bgra.Length} bytes for {width} × {height} BGRA pixels", nameof(bgra));
        var grid = new Grid(width, height);
        var points = grid.NewPoints();
        int at = 0;
        for (int band = 0; band < grid.Bands; band++) at = grid.Take(bgra.Slice(grid.Row(band) * width * 4, width * 4), band, points, at);
        return points;
    }

    /// The same points read a row at a time (`row(y, buffer)` puts row y's BGRA in `buffer`; the rows are asked for top
    /// to bottom, one a band), so a big picture never has to be in memory whole.
    public static byte[] Sample(int width, int height, Action<int, byte[]> row)
    {
        var grid = new Grid(width, height);
        var points = grid.NewPoints();
        var buffer = new byte[width * 4];
        int at = 0;
        for (int band = 0; band < grid.Bands; band++)
        {
            row(grid.Row(band), buffer);
            at = grid.Take(buffer, band, points, at);
        }
        return points;
    }

    /// The palette of the points Sample gave (up to `count` colours, kept to 3–10). Points all wholly transparent give
    /// their mean colour, so a picture that is there never has an empty palette.
    public static List<PaletteColor> Of(ReadOnlySpan<byte> points, int count = DefaultCount)
    {
        if (points.Length % 4 != 0) throw new ArgumentException($"{points.Length} bytes are no whole BGRA points", nameof(points));
        count = Math.Clamp(count, MinCount, MaxCount);
        var pixels = MemoryMarshal.Cast<byte, uint>(points);
        var palette = new List<PaletteColor>(count);
        if (pixels.IsEmpty) return palette;
        uint least = Any(pixels, Opaque) ? Opaque : Any(pixels, 1) ? 1u : 0u;
        if (least == 0)
        {
            palette.Add(new PaletteColor(Mean(pixels), 1));
            return palette;
        }
        var colours = Colours(pixels, least);
        int n = colours.Values.Length;
        long total = 0;
        var l = new double[n];
        var a = new double[n];
        var b = new double[n];
        for (int i = 0; i < n; i++)
        {
            total += colours.Counts[i];
            (l[i], a[i], b[i]) = Lab(colours.Values[i]);
        }
        var merger = new Merger(l, a, b, colours.Counts);
        for (double t = Start; ; t *= Step)
        {
            merger.Run(t);
            if ((merger.Real(Meaningful * total) >= count && (double)merger.Swallowed() / total <= Swallow) || t * Step < Floor) break;
        }
        foreach (var (at, merged) in merger.Largest(count, Speck * total))
        {
            uint v = colours.Values[at];
            palette.Add(new PaletteColor(Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v), (double)merged / total));
        }
        return palette;
    }

    /// How far apart two colours are as the palette measures them (CIE76 ΔE): about 2.3 is a just-visible step, black
    /// to white is 100.
    public static double Distance(Color x, Color y)
    {
        var (l1, a1, b1) = Lab((uint)(x.R << 16 | x.G << 8 | x.B));
        var (l2, a2, b2) = Lab((uint)(y.R << 16 | y.G << 8 | y.B));
        return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
    }

    /// Sample's cells for a picture: `Step` across and down, `Across` cells a band, `Bands` bands.
    private readonly struct Grid
    {
        private readonly int width, height, step;
        public readonly int Across, Bands;

        public Grid(int width, int height)
        {
            (this.width, this.height) = (width, height);
            step = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((double)width * height / MaxPoints)));
            bool empty = width == 0 || height == 0;
            Across = empty ? 0 : (width + step - 1) / step;
            Bands = empty ? 0 : (height + step - 1) / step;
        }

        public byte[] NewPoints() => new byte[Across * Bands * 4];

        /// The row band `band` is read on (within the picture: the last band of a picture thinner than a step).
        public int Row(int band) => Math.Min(band * step + Offset(unchecked(R2Start + R2Down * (uint)band)), height - 1);

        /// Band `band`'s points copied from its row to `points` from `at`; where the next band's go.
        public int Take(ReadOnlySpan<byte> row, int band, byte[] points, int at)
        {
            var from = MemoryMarshal.Cast<byte, uint>(row); // a BGRA pixel at a time
            var to = MemoryMarshal.Cast<byte, uint>(points.AsSpan(at, Across * 4));
            uint r2 = unchecked(R2Start + R2Across * (uint)(band * Across)); // the sequence runs on across the bands
            for (int cell = 0; cell < Across; cell++, r2 = unchecked(r2 + R2Across)) to[cell] = from[Math.Min(cell * step + Offset(r2), width - 1)];
            return at + Across * 4;
        }

        /// A fraction (in 2³²nds) of the step, as a whole offset into the cell.
        private int Offset(uint fraction) => (int)((ulong)fraction * (uint)step >> 32);
    }

    /// Whether any point is at least `alpha` opaque.
    private static bool Any(ReadOnlySpan<uint> pixels, uint alpha)
    {
        foreach (uint p in pixels)
            if (p >> 24 >= alpha) return true;
        return false;
    }

    /// The mean colour of the points, each channel rounded half up.
    private static Color Mean(ReadOnlySpan<uint> pixels)
    {
        long r = 0, g = 0, b = 0;
        foreach (uint p in pixels)
        {
            r += p >> 16 & 0xFF;
            g += p >> 8 & 0xFF;
            b += p & 0xFF;
        }
        double n = pixels.Length;
        return Color.FromRgb(Half(r / n), Half(g / n), Half(b / n));
        static byte Half(double v) => (byte)Math.Floor(v + 0.5);
    }

    /// The exact colours (0xRRGGBB) of the points at least `least` opaque and how many points each, the most frequent
    /// first (of as many, the lower value first); past BinFrom colours, their 6-bit bins instead (see BinFrom).
    private static (uint[] Values, int[] Counts) Colours(ReadOnlySpan<uint> pixels, uint least)
    {
        // counted in an open-addressed table twice the points' size (a colour is never 0xFFFFFFFF, the empty mark)
        const uint Empty = uint.MaxValue;
        int size = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, pixels.Length * 2)), shift = 32 - BitOperations.Log2((uint)size);
        var keys = new uint[size];
        var tally = new int[size];
        Array.Fill(keys, Empty);
        int distinct = 0;
        foreach (uint p in pixels)
        {
            if (p >> 24 < least) continue;
            uint v = p & 0xFFFFFF;
            int at = (int)(unchecked(v * 2654435769u) >> shift); // Fibonacci hashing: neighbouring colours spread apart
            while (keys[at] != v)
            {
                if (keys[at] == Empty)
                {
                    keys[at] = v;
                    distinct++;
                    break;
                }
                at = (at + 1) & (size - 1);
            }
            tally[at]++;
        }
        var order = new long[distinct];
        for (int at = 0, i = 0; at < size; at++)
            if (keys[at] != Empty) order[i++] = Ordered(keys[at], tally[at]);
        order = Sorted(order);
        if (distinct > BinFrom)
        {
            // most frequent first already, so the first colour seen in a bin is the one it stands as
            var slot = new int[1 << 18];
            Array.Fill(slot, -1);
            var values = new List<uint>();
            var counts = new List<int>();
            foreach (long o in order)
            {
                var (v, n) = Unordered(o);
                int bin = (int)((v >> 18 & 63) << 12 | (v >> 10 & 63) << 6 | (v >> 2 & 63));
                if (slot[bin] < 0)
                {
                    slot[bin] = values.Count;
                    values.Add(v);
                    counts.Add(0);
                }
                counts[slot[bin]] += n;
            }
            order = new long[values.Count];
            for (int i = 0; i < order.Length; i++) order[i] = Ordered(values[i], counts[i]);
            order = Sorted(order);
        }
        var outValues = new uint[order.Length];
        var outCounts = new int[order.Length];
        for (int i = 0; i < order.Length; i++) (outValues[i], outCounts[i]) = Unordered(order[i]);
        return (outValues, outCounts);
    }

    /// A colour and its count as one number that sorts the most frequent first, then the lower value (counts are at most
    /// the points, under 2³¹).
    private static long Ordered(uint value, int count) => (long)(int.MaxValue - count) << 24 | value;

    private static (uint Value, int Count) Unordered(long o) => ((uint)(o & 0xFFFFFF), int.MaxValue - (int)(o >> 24));

    /// Ordered numbers sorted, Digit bits a pass from the lowest (a radix sort: several times quicker here than a
    /// comparison sort of the ten thousand colours of a photo), only as far up as they differ.
    private static long[] Sorted(long[] order)
    {
        const int Digit = 11;
        long low = long.MaxValue, high = 0;
        foreach (long o in order) (low, high) = (Math.Min(low, o), Math.Max(high, o));
        int bits = order.Length < 2 ? 0 : 64 - BitOperations.LeadingZeroCount((ulong)(low ^ high));
        var spare = new long[order.Length];
        var start = new int[1 << Digit];
        for (int shift = 0; shift < bits; shift += Digit)
        {
            Array.Clear(start);
            foreach (long o in order) start[(int)(o >> shift) & ((1 << Digit) - 1)]++;
            for (int d = 0, sum = 0; d < start.Length; d++) (start[d], sum) = (sum, sum + start[d]);
            foreach (long o in order) spare[start[(int)(o >> shift) & ((1 << Digit) - 1)]++] = o;
            (order, spare) = (spare, order);
        }
        return order;
    }

    /// The greedy merge at one tolerance after another over the colours (most frequent first). Each run puts the colours
    /// in cells a tolerance wide on every axis, so a colour looks only at the 27 cells around its own: any colour within
    /// the tolerance lies there, and which colours merge is the same as when every colour is looked at.
    private sealed class Merger
    {
        private readonly double[] l, a, b, fromL, fromA, fromB; // the colours, and each one's place from the lowest
        private readonly int[] counts, cell, members, kept, merged;
        private readonly bool[] alive;
        private readonly double spanL, spanA, spanB;
        private int keptCount;

        public Merger(double[] l, double[] a, double[] b, int[] counts)
        {
            (this.l, this.a, this.b, this.counts) = (l, a, b, counts);
            (fromL, spanL) = Offsets(l);
            (fromA, spanA) = Offsets(a);
            (fromB, spanB) = Offsets(b);
            int n = counts.Length;
            alive = new bool[n];
            cell = new int[n];
            members = new int[n];
            kept = new int[n];
            merged = new int[n];
        }

        /// The colours left at tolerance `t`, each with the points of those it took in.
        public void Run(double t)
        {
            int n = counts.Length;
            // cells a little wider than t, so rounding never puts two colours within t two cells apart
            double per = 1 / (t * (1 + 1e-9));
            int nl = (int)(spanL * per) + 1, na = (int)(spanA * per) + 1, nb = (int)(spanB * per) + 1;
            var first = new int[nl * na * nb + 1];
            for (int i = 0; i < n; i++)
            {
                cell[i] = ((int)(fromL[i] * per) * na + (int)(fromA[i] * per)) * nb + (int)(fromB[i] * per);
                first[cell[i] + 1]++;
            }
            for (int c = 1; c < first.Length; c++) first[c] += first[c - 1];
            var end = (int[])first.Clone(); // filled up to each cell's end, then kept at the end of the colours still in it
            for (int i = 0; i < n; i++) members[end[cell[i]]++] = i; // each cell's colours most frequent first
            Array.Fill(alive, true);
            double t2 = t * t;
            keptCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (!alive[i]) continue;
                int sum = counts[i], c = cell[i], cb = c % nb, ca = c / nb % na, cl = c / nb / na;
                for (int x = Math.Max(0, cl - 1); x <= Math.Min(nl - 1, cl + 1); x++)
                    for (int y = Math.Max(0, ca - 1); y <= Math.Min(na - 1, ca + 1); y++)
                        for (int z = Math.Max(0, cb - 1); z <= Math.Min(nb - 1, cb + 1); z++)
                        {
                            // the colours of the cell looked at, those taken in and those already kept dropped from it as
                            // it is read (no later colour needs them), so the next look reads fewer
                            int near = (x * na + y) * nb + z, still = first[near];
                            for (int k = first[near]; k < end[near]; k++)
                            {
                                int j = members[k];
                                if (j <= i || !alive[j]) continue;
                                double dl = l[j] - l[i], da = a[j] - a[i], db = b[j] - b[i];
                                if (dl * dl + da * da + db * db < t2)
                                {
                                    alive[j] = false;
                                    sum += counts[j];
                                }
                                else members[still++] = j;
                            }
                            end[near] = still;
                        }
                kept[keptCount] = i;
                merged[keptCount++] = sum;
            }
        }

        /// How many colours left hold at least `points`.
        public int Real(double points)
        {
            int real = 0;
            for (int k = 0; k < keptCount; k++)
                if (merged[k] >= points) real++;
            return real;
        }

        /// The points the largest colour left (the more frequent of equals) took in from others.
        public int Swallowed()
        {
            int top = 0;
            for (int k = 1; k < keptCount; k++)
                if (merged[k] > merged[top]) top = k;
            return merged[top] - counts[kept[top]];
        }

        /// Up to `count` of the colours left, the largest first (of equals, the more frequent), those under `speck` points
        /// left out but the largest always kept: each one's index and points.
        public List<(int At, int Merged)> Largest(int count, double speck)
        {
            var order = new long[keptCount];
            for (int k = 0; k < keptCount; k++) order[k] = (long)(int.MaxValue - merged[k]) << 31 | (uint)k;
            Array.Sort(order);
            var largest = new List<(int, int)>(count);
            foreach (long o in order)
            {
                int k = (int)(o & int.MaxValue);
                if (largest.Count == count || (largest.Count > 0 && merged[k] < speck)) break;
                largest.Add((kept[k], merged[k]));
            }
            return largest;
        }

        /// Each value less the lowest, and how far the highest is from it.
        private static (double[] From, double Span) Offsets(double[] v)
        {
            double min = double.MaxValue, max = double.MinValue;
            foreach (double x in v) (min, max) = (Math.Min(min, x), Math.Max(max, x));
            var from = new double[v.Length];
            for (int i = 0; i < v.Length; i++) from[i] = v[i] - min;
            return (from, max - min);
        }
    }

    /// A 0xRRGGBB colour in CIE L*a*b* (D65), in extcolors' steps and order of operations.
    private static (double L, double A, double B) Lab(uint v)
    {
        const double Eps = 216.0 / 24389.0, Kappa = 24389.0 / 27.0;
        double r = Linear[v >> 16 & 0xFF], g = Linear[v >> 8 & 0xFF], b = Linear[v & 0xFF];
        double fx = F((r * 0.4124564 + g * 0.3575761 + b * 0.1804375) / 0.95047);
        double fy = F(r * 0.2126729 + g * 0.7151522 + b * 0.0721750);
        double fz = F((r * 0.0193339 + g * 0.1191920 + b * 0.9503041) / 1.08883);
        return (116.0 * fy - 16.0, 500.0 * (fx - fy), 200.0 * (fy - fz));
        static double F(double t) => t > Eps ? Math.Cbrt(t) : (Kappa * t + 16.0) / 116.0;
    }

    private static double[] MakeLinear()
    {
        var linear = new double[256];
        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;
            linear[i] = x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return linear;
    }
}
