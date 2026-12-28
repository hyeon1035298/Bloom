using System;

namespace Bloom.Ui;

/// Where the bars of the token blocks stand on their width (TokenDays): how wide each is, and the room between two. The first
/// starts at the left end and the last ends at the right one, over the words written there.
internal readonly record struct BarPlaces(double Wide, double Gap)
{
    /// A bar is never thinner than is seen, nor a slab where there are only a few.
    public const double Least = 2, Most = 18;

    /// The room between two bars: a part of the way from one to the next, and at least so much.
    private const double GapPart = 0.3, GapLeast = 2;

    /// From one bar's left side to the next one's.
    public double Step => Wide + Gap;

    public static BarPlaces Of(double width, int count)
    {
        if (count <= 0 || width <= 0) return default;
        if (count == 1) return new BarPlaces(Math.Min(Most, width), 0);
        double gap = Math.Max(GapLeast, GapPart * width / (count - GapPart)), wide = Math.Clamp((width + gap) / count - gap, Least, Most);
        return new BarPlaces(wide, Math.Max(0, (width - count * wide) / (count - 1)));
    }
}
