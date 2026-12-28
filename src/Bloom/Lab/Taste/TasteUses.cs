using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;

namespace Bloom.Lab;

/// Where the colours of a taste lie on a piece's picture, read off its pixels: the places a chosen colour is framed at.
/// The picture is looked at in small cells; cells of the same colour near each other are one place, so a line of words
/// is one, and a place inside a larger one of its colour is left out (the holes of letters on their ground).
internal static class TasteUses
{
    /// How wide a piece's picture is read for this.
    public const int ReadWidth = 640;

    /// The side of a cell in pixels, the share of it a colour has to cover, and how far a pixel may be off (per channel).
    private const int Cell = 4, Off = 10;
    private const double Covered = 0.3;

    /// Cells this far apart are one place; a place of fewer cells is a stray edge; and at most this many places.
    private const int Reach = 2, Least = 3, Most = 10;

    /// Whether two "#rrggbb" are the same colour to the eye.
    public static bool Same(string one, string other) => ColorBook.Parse(one) is { } a && ColorBook.Parse(other) is { } b
        && Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) <= SameOff;

    private const int SameOff = 3;

    /// For each of `hexes` its places on `picture`, as shares (0–1) of its sides, the largest first.
    public static IReadOnlyList<IReadOnlyList<Rect>> Find(BitmapSource picture, IReadOnlyList<string> hexes)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(hexes);
        var colours = hexes.Select(h => ColorBook.Parse(h) ?? default).ToArray();
        int width = picture.PixelWidth, height = picture.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, stride, 0);
        int columns = (width + Cell - 1) / Cell, rows = (height + Cell - 1) / Cell;
        var counts = colours.Select(_ => new byte[columns * rows]).ToArray();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = y * stride + x * 4, best = -1, nearest = Off + 1;
                for (int c = 0; c < colours.Length; c++)
                {
                    int off = Math.Max(Math.Abs(pixels[at] - colours[c].B), Math.Max(Math.Abs(pixels[at + 1] - colours[c].G), Math.Abs(pixels[at + 2] - colours[c].R)));
                    if (off < nearest) (nearest, best) = (off, c);
                }
                if (best >= 0) counts[best][y / Cell * columns + x / Cell]++;
            }
        return counts.Select(c => (IReadOnlyList<Rect>)Places(c, columns, rows, width, height)).ToList();
    }

    private static List<Rect> Places(byte[] count, int columns, int rows, int width, int height)
    {
        int needed = (int)Math.Ceiling(Cell * Cell * Covered);
        var found = new List<(Rect Place, int Cells)>();
        var seen = new bool[count.Length];
        var next = new Stack<int>();
        for (int start = 0; start < count.Length; start++)
        {
            if (seen[start] || count[start] < needed) continue;
            int left = columns, top = rows, right = 0, bottom = 0, cells = 0;
            seen[start] = true;
            next.Push(start);
            while (next.TryPop(out int at))
            {
                int x = at % columns, y = at / columns;
                cells++;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                for (int ny = Math.Max(0, y - Reach); ny <= Math.Min(rows - 1, y + Reach); ny++)
                    for (int nx = Math.Max(0, x - Reach); nx <= Math.Min(columns - 1, x + Reach); nx++)
                    {
                        int n = ny * columns + nx;
                        if (seen[n] || count[n] < needed) continue;
                        seen[n] = true;
                        next.Push(n);
                    }
            }
            if (cells >= Least) found.Add((new Rect(new Point(left * Cell, top * Cell), new Point(Math.Min(width, (right + 1) * Cell), Math.Min(height, (bottom + 1) * Cell))), cells));
        }
        var kept = new List<Rect>();
        foreach (var (place, _) in found.OrderByDescending(f => f.Place.Width * f.Place.Height))
        {
            if (kept.Count == Most) break;
            if (!kept.Exists(k => k.Contains(place))) kept.Add(place);
        }
        return kept.Select(r => new Rect(r.X / width, r.Y / height, r.Width / width, r.Height / height)).ToList();
    }
}
