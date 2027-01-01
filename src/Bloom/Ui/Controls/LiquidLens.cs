using System;
using System.Windows;

namespace Bloom.Ui;

/// The glass over a slider's line, and what the line looks like through it. Along the line it lies from `From` to `To`,
/// across it `Half` to either side, its ends round. `Bar` is half the line's thickness and `Zoom` how much larger the flat
/// middle shows it. `Before` and `After` (0–1): how far the line runs up inside either rim; none where it ends there itself.
///
/// The rim is a bevel: the closer to it, the nearer to the line's middle it looks. So a line that is straight under the glass
/// is straight in its middle, and climbs along the inside of each round end.
internal readonly record struct LiquidLens(double From, double To, double Half, double Bar, double Zoom, double Before, double After)
{
    /// How deep the bevel is, as a part of Half, and how high on a round end the line climbs at most, the same.
    private const double Bevel = 0.42, Climb = 0.9;

    /// The points on one bevel. They stand closer near the rim, where the line bends.
    private const int Steps = 12;

    public double Middle => (From + To) / 2;

    /// Half the line's thickness in the middle of the glass.
    public double Thick => Bar * Zoom;

    /// Where a point of the line is seen, no further than the rim.
    public double Seen(double along) => Math.Clamp(Middle + (along - Middle) * Zoom, From, To);

    /// One side of the line as it is seen, from the rim it comes in at to the one it leaves by: X along the line, Y off its
    /// middle. The other side mirrors it.
    public Point[] Side()
    {
        var side = new Point[2 * (Steps + 2)];
        for (int i = 0; i <= Steps; i++)
        {
            double part = i / (double)Steps, depth = part * part;
            var (x, y) = At(depth, Before);
            side[i] = new Point(From + x, y);
            (x, y) = At(depth, After);
            side[^(i + 1)] = new Point(To - x, y);
        }
        side[Steps + 1] = new Point(From + Half, Thick);
        side[Steps + 2] = new Point(To - Half, Thick);
        return side;
    }

    /// How much of `side` lies before `along`. Near a rim it turns back on itself, so the search starts from the middle.
    public static int Count(ReadOnlySpan<Point> side, double along)
    {
        int middle = side.Length / 2, count = middle;
        while (count > 0 && side[count - 1].X >= along) count--;
        if (count < middle) return count;
        while (count < side.Length && side[count].X < along) count++;
        return count;
    }

    /// The point of the line's side at `depth` into the bevel (0 the rim, 1 its foot), from the end of the glass. Every
    /// point off the middle by y shows the line at y × see, and its side is where that is Bar.
    private (double X, double Y) At(double depth, double climbs)
    {
        double top = Thick + Math.Max(0, Half * Climb - Thick) * climbs;
        double rim = Bar / top, see = rim + (1 / Zoom - rim) * depth * (2 - depth);
        double y = Bar / see, ring = Half * (1 - depth * Bevel);
        return (Half - Math.Sqrt(Math.Max(0, ring * ring - y * y)), y);
    }
}
