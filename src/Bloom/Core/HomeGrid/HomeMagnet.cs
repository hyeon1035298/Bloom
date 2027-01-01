using System;
using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// What a pulled line of the home holds on to.
internal static class HomeMagnet
{
    /// It lies on another line it is this near to, in dip, and from the greater distance on it is with the pointer again.
    public const double Catch = 3, Reach = 10;

    /// Letting go of that line it goes faster than the pointer until it is with it again, but not so many times as fast.
    public const double Faster = 2;

    /// The lines a pulled one can meet: the ends of the blocks beside it, never of those it moves. An upright one also meets
    /// whole tracks. `from` to `to`: how long the pulled one is.
    public static double[] Marks(HomePlan plan, bool upright, double from, double to)
    {
        IEnumerable<double> lines = upright ? Enumerable.Range(1, HomeGrid.Tracks - 1).Select(t => (double)t) : [];
        lines = lines.Concat(plan.Boxes.Values.Where(b => b.End(!upright) < from + Epsilon || b.Start(!upright) > to - Epsilon).SelectMany(b => new[] { b.Start(upright), b.End(upright) }));
        List<double> marks = [];
        foreach (double line in lines.Order())
            if (marks.Count == 0 || line - marks[^1] >= Epsilon) marks.Add(line);
        return [.. marks];
    }

    /// Where a line pulled to `at` is drawn: it holds on to one it comes to, and catches up with the pointer again. It never
    /// jumps, and where it is drawn is where it stays. `from`: where it was taken, which is with the pointer however near to a
    /// line that is. `unit`: the dip of one in `at`. `On`: it lies on that line.
    public static (double At, bool On) Meet(double at, double from, IReadOnlyList<double> lines, double unit)
    {
        if (lines.Count == 0) return (at, false);
        int i = Enumerable.Range(0, lines.Count).MinBy(n => Math.Abs(lines[n] - at));
        double apart = Math.Min(i > 0 ? lines[i] - lines[i - 1] : double.PositiveInfinity, i < lines.Count - 1 ? lines[i + 1] - lines[i] : double.PositiveInfinity) * unit;
        double near = Math.Min(Reach, apart / 2), off = (at - lines[i]) * unit, taken = (from - lines[i]) * unit;
        if (Math.Abs(taken) > Epsilon && taken > 0 == off > 0) near = Math.Min(near, Math.Abs(taken));
        double hold = near * Catch / Reach;
        if (Math.Abs(off) >= near) return (at, false);
        return (lines[i] + Math.Sign(off) * Math.Max(0, Math.Abs(off) - hold) * near / (near - hold) / unit, Math.Abs(off) <= hold);
    }
}
