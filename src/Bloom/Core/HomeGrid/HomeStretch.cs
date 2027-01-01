using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using static Bloom.Core.HomePlanLines;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// Gaps or the edges of a block from the press to the let-go. It is always the home at the press and the whole way of the hand, so
/// back where it began the home is the one from before.
internal sealed class HomeStretch
{
    /// So far past its limit the hand is told why the line stays, and what changes by less is no change, in dip.
    private const double Told = 3, Seen = 1;

    /// A line that is pulled: where it was, from where to where it runs and the lines it can meet.
    private sealed record Line(bool Upright, double At, double From, double To, double[] Marks);

    /// Block `Key` ends on the pulled line, which lies `At` there; both together run `From` there `To` there.
    public readonly record struct Meeting(bool Upright, string Key, double At, double From, double To);

    private readonly HomeGrip grip;
    private readonly Line? level, upright;

    public HomeStretch(HomeGrip grip)
    {
        // Every frame asks for the least sizes of the same blocks.
        this.grip = grip = grip with { Start = grip.Start.For(grip.Start.Fit.Remembering()) };
        Plan = grip.Start;
        if (grip.Foot is { } foot)
        {
            var box = Plan.Boxes[foot];
            level = Of(false, box.Bottom, box.Left, box.Right);
        }
        else if (grip.Level.Count > 0) level = Of(false, grip.Level[0].Line.Top, grip.Level.Min(s => s.Line.Left), grip.Level.Max(s => s.Line.Right));
        if (grip.Across) upright = Of(true, grip.Upright[0].Line.Left, grip.Upright.Min(s => s.Line.Top), grip.Upright.Max(s => s.Line.Bottom));

        Line Of(bool across, double at, double from, double to) => new(across, at, from, to, HomeMagnet.Marks(grip.Start, across, from, to));
    }

    public HomeGrip Grip => grip;

    /// The home as it is now. Let go, it is just this.
    public HomePlan Plan { get; private set; }
    public HomeStop Stop { get; private set; }
    public Meeting? Met { get; private set; }

    /// The hand has gone `by` dip from the press. `free`: the line holds on to no other.
    public HomePlan Pull(Vector by, bool free)
    {
        Met = null;
        return Go(To(upright, by.X, grip.Start.Fit.Track), To(level, by.Y, 1));

        double To(Line? line, double way, double unit)
        {
            if (line is null) return 0;
            double to = line.At + way / unit;
            if (free) return to - line.At;
            var (at, on) = HomeMagnet.Meet(to, line.At, line.Marks, unit);
            if (on && Beside(line, at) is { } met) Met = met;
            return at - line.At;
        }
    }

    /// A step of the keyboard, one track or one row, or a dip with `fine`, on another line if one is near there. `on`: down or
    /// to the right.
    public HomePlan Step(bool on, bool fine)
    {
        var line = (level ?? upright)!;
        double unit = line.Upright ? grip.Start.Fit.Track : 1, step = fine ? 1 / unit : line.Upright ? 1 : HomeGrid.Module;
        double to = line.At + (on ? step : -step);
        double[] near = fine ? [] : [.. line.Marks.Where(m => (on ? m > line.At + Epsilon : m < line.At - Epsilon) && Math.Abs(m - to) * unit <= HomeMagnet.Reach)];
        double by = (near.Length == 0 ? to : near.MinBy(m => Math.Abs(m - to))) - line.At;
        return Go(line.Upright ? by : 0, line.Upright ? 0 : by);
    }

    /// The block nearest to the line that ends on it.
    private Meeting? Beside(Line line, double at)
    {
        double Off(HomeBox b) => Math.Max(line.From - b.End(!line.Upright), b.Start(!line.Upright) - line.To);
        var near = grip.Start.Boxes.Where(b => Off(b.Value) > -Epsilon && (HomePlanShape.Near(b.Value.Start(line.Upright), at) || HomePlanShape.Near(b.Value.End(line.Upright), at)))
            .OrderBy(b => Off(b.Value)).FirstOrDefault();
        return near.Key is not { } key ? null
            : new Meeting(line.Upright, key, at, Math.Min(line.From, near.Value.Start(!line.Upright)), Math.Max(line.To, near.Value.End(!line.Upright)));
    }

    private HomePlan Go(double across, double down)
    {
        Stop = HomeStop.None;
        var next = grip.Start;
        double track = next.Fit.Track;
        if (upright is not null)
        {
            var ends = grip.Upright.Select(s => Reach(grip.Start, s)).ToArray();
            if ((ends.Max(e => e.Least) - across) * track > Told) Stop = HomeStop.Left;
            if ((across - ends.Min(e => e.Most)) * track > Told) Stop = HomeStop.Right;
            next = HomePlanLines.Pull(next, grip.Upright, across);
            if (Stop == HomeStop.None && Past(next, grip.Upright, across > 0, b => b.Width * track)) Stop = across > 0 ? HomeStop.PastRight : HomeStop.PastLeft;
        }
        if (level is not null)
        {
            (double Least, double Most)[] ends = grip.Foot is { } foot ? [FootReach(next, foot)] : [.. grip.Level.Select(s => Reach(next, s))];
            if (ends.Max(e => e.Least) - down > Told) Stop = grip.Foot is null ? HomeStop.Above : HomeStop.Level;
            if (down - ends.Min(e => e.Most) > Told) Stop = HomeStop.Highest;
            double high = next.High;
            next = grip.Foot is { } own ? Foot(next, own, down) : HomePlanLines.Pull(next, grip.Level, down);
            if (Stop == HomeStop.None && grip.Foot is null)
                Stop = down > 0 && next.High > high + Seen ? HomeStop.Longer
                    : Past(next, grip.Level, down > 0, b => b.Height) ? down > 0 ? HomeStop.PastBelow : HomeStop.PastAbove : HomeStop.None;
        }
        return Plan = next;
    }

    /// Whether a block gives that is not at the line itself. The nearest gives first, so that has nothing left then.
    private bool Past(HomePlan next, IReadOnlyList<HomeSeam> seams, bool on, Func<HomeBox, double> size)
    {
        var nearest = seams.SelectMany(s => s.Along(grip.Start, before: !on)).ToHashSet();
        return next.Boxes.Any(b => size(b.Value) < size(grip.Start.Boxes[b.Key]) - Seen && !nearest.Contains(b.Key));
    }
}
