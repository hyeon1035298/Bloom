using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ocr.GoogleLens;

/// A Lens reading as 제자리 번역's blocks: each paragraph Lens found is one block (Lens groups the lines itself, so
/// CoverBlocks.Group is not needed), at its lines' places in the area's pixels, with its translation. The colours are the
/// ones Lens gives for the translation; where it gives none, the ones CoverBlocks takes from the screen.
internal static class LensBlocks
{
    /// `bgra` the area's pixels, `width` × `height`: the picture the reading was made of. → each block with its
    /// translation (null where Lens made none: text already in the target language), in Lens's order.
    public static List<(CoverBlock block, string? translation)> Make(LensReading reading, byte[] bgra, int width, int height)
    {
        var list = new List<(CoverBlock, string?)>();
        foreach (var p in reading.Paragraphs)
        {
            var lines = p.Lines.Zip(p.Boxes)
                .Where(l => l.First.Length > 0 && Sane(l.Second))
                .Select(l => (text: l.First, lens: l.Second, rect: Rect(l.Second, width, height)))
                .Where(l => l.rect.Width > 0 && l.rect.Height > 0)
                .ToList();
            if (lines.Count == 0) continue;
            var box = lines[0].rect;
            foreach (var l in lines) box.Union(l.rect);
            box.Intersect(new Rect(0, 0, width, height));
            if (box.IsEmpty) continue;
            var heights = lines.Select(l => LineHeight(l.rect, l.lens, width, height)).OrderBy(h => h).ToList();
            var block = new CoverBlock(box, CoverBlocks.Join(lines.Select(l => l.text)), heights[heights.Count / 2]);
            var taken = CoverBlocks.Colour(block, bgra, width, height);
            block = taken with
            {
                Back = Opaque(p.BackColor) ?? taken.Back,
                Fore = Opaque(p.TextColor) ?? taken.Fore,
            };
            list.Add((block, p.Translation));
        }
        return list;
    }

    /// A box the area can hold: every value a number, the size above 0 (a Rect of a negative size throws).
    private static bool Sane(LensBox b) =>
        double.IsFinite(b.CenterX) && double.IsFinite(b.CenterY) && double.IsFinite(b.Rotation)
        && double.IsFinite(b.Width) && double.IsFinite(b.Height) && b.Width > 0 && b.Height > 0;

    /// A line's box in the area's pixels: the upright rectangle round it when Lens found it turned.
    private static Rect Rect(LensBox b, int width, int height)
    {
        double w = b.Width * width, h = b.Height * height;
        double cos = Math.Abs(Math.Cos(b.Rotation)), sin = Math.Abs(Math.Sin(b.Rotation));
        double rw = w * cos + h * sin, rh = w * sin + h * cos;
        return new Rect(b.CenterX * width - rw / 2, b.CenterY * height - rh / 2, rw, rh);
    }

    /// The letters' height: the upright box's own height for level text, the box's short side when turned.
    private static double LineHeight(Rect upright, LensBox line, int width, int height) =>
        Math.Abs(line.Rotation) < Level ? upright.Height : Math.Min(line.Height * height, line.Width * width);

    /// A turn smaller than this (radians, about 3°) is level text.
    private const double Level = 0.05;

    /// An ARGB colour Lens gave, or null when it gave none (or a see-through one).
    private static Color? Opaque(uint argb) =>
        argb >> 24 == 0 ? null : Color.FromRgb((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
