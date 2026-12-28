using System;

namespace Bloom.Ui;

/// How one or two groups of icons lie in the width a strip has (FavStrip): how many cells each group has on a line, how
/// wide every cell is, and whether the second group stands beside the first or under it.
internal readonly record struct StripPlan(int First, int Second, double Cell, bool Beside)
{
    /// A cell: at most as wide as this, from the left, so that a few icons stay together; and no narrower than this, for a
    /// name to be read.
    public const double Widest = 108, Least = 80;

    /// The lines a group goes on to before the strip scrolls sideways instead.
    public const int MostLines = 3;

    /// Between two groups: the line and the room on both sides of it, beside each other and one above the other.
    public const double Divider = 15, Fold = 17;

    /// `first` and `second` icons (0: one group alone) in `width`. All of them stand on one line where it holds them; else
    /// each group has lines of its own, about as many icons on each, and one group's cells stand under the other's.
    public static StripPlan Of(double width, int first, int second)
    {
        double parted = second > 0 ? Divider : 0;
        if ((first + second) * Least + parted <= width)
            return new(first, second, Math.Min(Widest, (width - parted) / Math.Max(1, first + second)), true);
        int fits = Math.Max(1, (int)(width / Least));
        int one = OnALine(first, fits), other = OnALine(second, fits), most = Math.Max(one, other);
        if (most <= fits) (one, other) = (most, most); // else that group scrolls, and the other need not
        return new(one, other, Math.Clamp(width / most, Least, Widest), false);
    }

    /// How many of `count` icons stand on each line where `fits` can.
    private static int OnALine(int count, int fits) => count == 0 ? 0 : LinesOf(count, Math.Min(MostLines, LinesOf(count, fits)));

    /// How often `across` goes into `count`, rounded up.
    public static int LinesOf(int count, int across) => across <= 0 ? 0 : (count + across - 1) / across;

    /// How wide the cells are together, which is more than the width there is where the strip scrolls.
    public double Wide(int first, int second) => Beside ? (First + Second) * Cell + (second > 0 ? Divider : 0)
        : Math.Max(Math.Min(First, first), Math.Min(Second, second)) * Cell;
}
