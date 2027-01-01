using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// What there is to take hold of in a home besides its blocks, worked out once for a home. `sides`: widths can change, which
/// they cannot where the window is too narrow for the home as it is kept. Points are in dip, from the corner of the first block.
internal sealed class HomeGrips(HomePlan plan, bool sides)
{
    /// A gap is taken so far to both sides of its middle, by a finger further.
    private const double Reach = 10, TouchReach = 16;

    /// The edges of the chosen block are inside it, from the nearer distance on to the further one, by a finger to the furthest.
    private const double Rim = 4, Inner = 16, TouchInner = 24;

    /// Neither reaches further into a block than this part of it, so that a low one can still be taken by itself.
    private const double Into = 1 / 4.0;

    private readonly List<HomeSeam> seams = [.. HomePlanLines.Seams(plan).Where(s => sides || !s.Upright)];
    private List<(Point At, List<HomeSeam> Seams)>? crossings;
    private readonly Dictionary<(string, bool), HomeGrip?> edges = [];

    public HomePlan Plan => plan;

    private double X(double tracks) => tracks * plan.Fit.Track - HomeGrid.Gap / 2;
    private static double Y(double dip) => dip - HomeGrid.Gap / 2;

    /// `chosen`: the chosen block, or the blocks of the chosen plate; its edges come before the gaps. Null: nothing but a block,
    /// or nothing at all.
    public HomeGrip? At(Point p, IReadOnlyList<string> chosen, bool touch = false)
    {
        if (chosen.Count > 0 && chosen.All(plan.Boxes.ContainsKey) && Edge(p, chosen, touch ? TouchInner : Inner) is { } own) return own;
        double reach = touch ? TouchReach : Reach;
        Rect? block = plan.Faces.Values.Where(b => b.Contains(p)).Cast<Rect?>().FirstOrDefault();
        bool down = block is not { } b1 || Math.Min(p.Y - b1.Top, b1.Bottom - p.Y) < b1.Height * Into;
        bool across = block is not { } b2 || Math.Min(p.X - b2.Left, b2.Right - p.X) < b2.Width * Into;
        if (down && across)
            foreach (var (at, meet) in crossings ??= HomePlanLines.Crossings(seams))
                if (Math.Abs(X(at.X) - p.X) <= reach && Math.Abs(Y(at.Y) - p.Y) <= reach)
                    return new HomeGrip(plan, meet.FindAll(s => !s.Upright), meet.FindAll(s => s.Upright), []);
        return seams.Find(s => s.Upright
            ? across && Math.Abs(X(s.Line.Left) - p.X) <= reach && p.Y >= Y(s.Line.Top) && p.Y <= Y(s.Line.Bottom)
            : down && Math.Abs(Y(s.Line.Top) - p.Y) <= reach && p.X >= X(s.Line.Left) && p.X <= X(s.Line.Right)) is { } seam ? Of(seam) : null;
    }

    private HomeGrip Of(HomeSeam seam) => seam.Upright ? new(plan, [], [seam], []) : new(plan, [seam], [], []);

    private HomeGrip? Edge(Point p, IReadOnlyList<string> own, double inner)
    {
        var box = own.Select(k => plan.Faces[k]).Aggregate(Rect.Union);
        double left = p.X - box.Left, right = box.Right - p.X, low = box.Bottom - p.Y;
        if (Math.Min(Math.Min(left, right), Math.Min(low, p.Y - box.Top)) <= Rim) return null;
        double wide = Math.Min(inner, box.Width * Into);
        var side = right < wide ? Side(own, right: true, p.Y) : null;
        side ??= left < wide ? Side(own, right: false, p.Y) : null;
        if (low >= Math.Min(inner, box.Height * Into)) return side;
        string foot = Member(own, k => plan.Faces[k].Bottom, k => plan.Faces[k] is var f ? Math.Max(f.Left - p.X, p.X - f.Right) : 0);
        return side is null ? new HomeGrip(plan, [], [], own, foot) : side with { Foot = foot };
    }

    /// One side of a block or a plate as a gap to pull: the shortest stretch of that line, for a plate by its block nearest to
    /// `y`. Null: it is the edge of the home.
    public HomeGrip? Side(IReadOnlyList<string> own, bool right, double y = double.PositiveInfinity)
    {
        if (!sides) return null;
        string key = Member(own, k => right ? plan.Faces[k].Right : -plan.Faces[k].Left, k => plan.Faces[k] is var f ? Math.Max(f.Top - y, y - f.Bottom) : 0);
        if (!edges.TryGetValue((key, right), out var grip))
            edges[(key, right)] = grip = HomePlanLines.Side(plan, key, right) is var (cut, seam) ? new HomeGrip(cut, [], [seam], own) : null;
        return grip is null || grip.Own.SequenceEqual(own) ? grip : grip with { Own = own };
    }

    /// The lower edge of a block or a plate.
    public HomeGrip Foot(IReadOnlyList<string> own) => new(plan, [], [], own, Member(own, k => plan.Faces[k].Bottom, k => -plan.Faces[k].Right));

    /// Of the blocks that end furthest out the one nearest to the hand.
    private static string Member(IReadOnlyList<string> own, Func<string, double> end, Func<string, double> away)
    {
        double last = own.Max(end);
        return own.Where(k => end(k) >= last - HomePrecision.Epsilon).MinBy(away)!;
    }

    /// The gap right under a block or a plate, or the shortest upright one with it along: the one on its right before the one on
    /// its left. Null: there is none.
    public HomeGrip? Beyond(IReadOnlyList<string> own, bool level)
    {
        bool Along(HomeSeam s, bool before) => !(before ? s.After : s.Before).Any(own.Contains) && s.Along(plan, before).Any(own.Contains);
        var ways = seams.AsEnumerable().Reverse().Where(s => s.Upright != level).ToArray();
        var seam = Array.Find(ways, s => Along(s, before: true)) ?? (level ? null : Array.Find(ways, s => Along(s, before: false)));
        return seam is null ? null : Of(seam);
    }
}
