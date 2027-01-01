using System;
using System.Numerics;

namespace Bloom.Core;

/// What a block can be at the width it has: the fewest modules it needs, the heights it has a design for, the one it comes
/// with, how wide it is at the least (dip), and how unwilling it is to change its height (one that shows what goes on now
/// gives way after one that shows what is past).
internal readonly record struct HomeSpec
{
    /// The narrowest a block of rows gets.
    public const double RowsWide = 160;

    /// The highest a block gets.
    public const int Most = 60;

    /// The price of an empty module in a block that always shows the same, and in a list, which fills it as things come.
    private const int Still = 10, Filling = 1;

    private readonly ulong designed; // a bit for each height

    public int Least { get; }
    public int Highest => HighestIn(designed);
    public int Usual { get; }
    public double Wide { get; }
    public int Stiff { get; }

    /// Content reflowed into a shorter band at this width. Its old automatic height is not a user choice.
    public bool CompactBand { get; init; }

    /// Only the heading is showing. Unlike other single-height designs this is a temporary view.
    public bool Closed { get; init; }

    /// The tracks past which it only gets emptier: what a new one is given at the most where there is another place for it. By
    /// hand it can have any.
    public int Widest { get; private init; } = HomeGrid.Tracks;

    /// What an empty module under its contents costs the home (HomeHeights).
    public int Empty { get; private init; } = Still;

    private HomeSpec(ulong designed, int usual, double wide, int stiff)
    {
        this.designed = designed;
        Least = BitOperations.TrailingZeroCount(designed);
        Usual = Math.Max(Least, usual);
        (Wide, Stiff) = (wide, stiff);
    }

    /// Every height from `least` to `most`.
    public static HomeSpec Between(int least, int most, int usual, double wide = RowsWide, int stiff = 1)
    {
        least = Math.Clamp(least, 0, Most);
        most = Math.Clamp(most, least, Most);
        return new(Upto(most) & ~(Upto(least) >> 1), usual, wide, stiff);
    }

    /// Those `heights` alone; the first is the one it comes with.
    public static HomeSpec Of(ReadOnlySpan<int> heights, double wide = RowsWide, int stiff = 1)
    {
        ulong all = 0;
        foreach (int h in heights) all |= 1ul << Math.Clamp(h, 0, Most);
        return new(all, heights[0], wide, stiff);
    }

    /// The same with `by` modules more over it (a head) at every height.
    public HomeSpec Raised(int by) => new(designed << by & Upto(Most), Usual + by, Wide, Stiff)
    {
        Widest = Widest,
        Empty = Empty,
        CompactBand = CompactBand,
    };

    public HomeSpec UpTo(int tracks) => this with { Widest = tracks };

    /// The same for a list with things still to come: rather room under its rows than a neighbour pressed together.
    public HomeSpec Fills() => this with { Empty = Filling };

    /// Several blocks sharing one place: all must fit, and a height useful to any of them is useful to the place.
    /// The one showing supplies the usual height.
    public HomeSpec With(HomeSpec other)
    {
        int least = Math.Max(Least, other.Least);
        ulong heights = (designed | other.designed) & ~(Upto(least) >> 1);
        return new HomeSpec(heights, Usual, Math.Max(Wide, other.Wide), Math.Max(Stiff, other.Stiff))
        {
            Widest = Math.Max(Widest, other.Widest),
            Empty = Math.Max(Empty, other.Empty),
        };
    }

    /// The empty modules in it at `height` (from Least on): what the highest design that fits leaves over.
    public int Air(int height) => height - HighestIn(designed & Upto(Math.Min(height, Most)));

    /// Whether it has a design for `height`.
    public bool Has(int height) => height is >= 0 and <= Most && (designed >> height & 1) != 0;

    private static ulong Upto(int height) => (1ul << height + 1) - 1;

    private static int HighestIn(ulong heights) => 63 - BitOperations.LeadingZeroCount(heights);
}
