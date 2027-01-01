using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Windows;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePlanLayout;
using static Bloom.Core.HomePlanShape;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// The sizes of a home: the gaps between its parts and the edges of a single block, pulled by so many dip down or so many
/// tracks to the right. A line gives as far as those behind it can, the nearest first.
internal static class HomePlanLines
{
    /// The part `high` dip high. The change begins at its foot or its head and goes on to the next block where one is at its least.
    /// `part` has the heights that are drawn.
    public static HomePart Sized(HomePart part, double wide, double high, bool foot, HomeFit fit)
    {
        if (part is Row row) return row with { Parts = [.. row.Parts.Select((p, i) => Sized(p, row.Tracks[i], high, foot, fit))] };
        if (part is not Pile pile) return (Block)part with { High = high, Own = true, Before = null };
        var parts = pile.Parts.ToArray();
        double left = high - Need(pile, wide, fit);
        for (int n = 0; n < parts.Length && Math.Abs(left) > 1e-9; n++)
        {
            int i = foot ? parts.Length - 1 - n : n;
            double now = Need(parts[i], wide, fit), next = Math.Max(Least(parts[i], wide, fit), now + left);
            if (next != now) parts[i] = Sized(parts[i], wide, next, foot, fit);
            left -= next - now;
        }
        return pile with { Parts = [.. parts] };
    }

    /// The part on `wide` tracks, the change beginning at its right or its left side. A size made by hand is a block's own.
    private static HomePart Widened(HomePart part, double wide, bool right, HomeFit fit)
    {
        if (part is Pile pile) return pile with { Parts = [.. pile.Parts.Select(p => Widened(p, wide, right, fit))] };
        if (part is not Row row) return (Block)part with { Before = null, LeftStrip = 0, RightStrip = 0 };
        var parts = row.Parts.ToArray();
        double[] tracks = [.. row.Tracks];
        double left = wide - tracks.Sum();
        for (int n = 0; n < parts.Length && Math.Abs(left) > 1e-12; n++)
        {
            int i = right ? parts.Length - 1 - n : n;
            double next = Math.Max(Slim(parts[i], fit), tracks[i] + left);
            parts[i] = Widened(parts[i], next, right, fit);
            left -= next - tracks[i];
            tracks[i] = next;
        }
        return row with { Parts = [.. parts], Tracks = [.. tracks] };
    }

    /// The blocks at the foot or the head of a part.
    private static IEnumerable<string> Ends(HomePart part, bool foot) => part switch
    {
        Row row => row.Parts.SelectMany(p => Ends(p, foot)),
        Pile pile => Ends(pile.Parts[foot ? ^1 : 0], foot),
        _ => part.Keys,
    };

    /// Every gap of the home.
    public static List<HomeSeam> Seams(HomePlan plan)
    {
        List<HomeSeam> seams = [];
        if (plan.Root is { } root) Add(root);
        return seams;

        void Add(HomePart part)
        {
            if (part is not Line line) return;
            var all = plan.Bounds(line.Keys);
            for (int i = 1; i < line.Parts.Length; i++)
            {
                string[] after = [.. line.Parts[i].Keys];
                var box = plan.Bounds(after);
                seams.Add(new HomeSeam(line is Row, [.. line.Parts[i - 1].Keys], after,
                    line is Row ? all with { Left = box.Left, Right = box.Left } : all with { Top = box.Top, Bottom = box.Top }));
            }
            foreach (var one in line.Parts) Add(one);
        }
    }

    /// The pile or row of a gap, and which of its parts is before the gap.
    private static (Line Line, int At) Find(HomePlan plan, HomeSeam seam)
    {
        var path = plan.Root!.PathTo(seam.Before)!;
        var line = (Line)path[^2];
        return (line, line.Parts.IndexOf(path[^1]));
    }

    /// How far a gap can go, in dip or tracks. Up and to the sides somebody has to give. Down the home can get higher.
    public static (double Least, double Most) Reach(HomePlan plan, HomeSeam seam)
    {
        var (line, at) = Find(plan, seam);
        var (before, after) = (line.Parts[..(at + 1)], line.Parts[(at + 1)..]);
        if (line is Row row)
            return (Math.Min(0, before.Sum(p => Slim(p, plan.Fit)) - row.Tracks[..(at + 1)].Sum()), Math.Max(0, row.Tracks[(at + 1)..].Sum() - after.Sum(p => Slim(p, plan.Fit))));
        double wide = plan.Bounds(line.Keys).Width;
        double Gives(IEnumerable<HomePart> parts) => parts.Sum(p => plan.Bounds(p.Keys).Height - Least(p, wide, plan.Fit));
        double Room(HomePart part, bool foot) => Most - Ends(part, foot).Max(k => plan.Boxes[k].Height);
        return (Math.Min(0, -Math.Min(Gives(before), Room(line.Parts[at + 1], foot: false))),
            Math.Max(0, Room(line.Parts[at], foot: true)));
    }

    /// The plan with a gap moved `by`, both sides together. What lies behind it gives way, the nearest first, each down to its
    /// least; when all under a level gap are at theirs the home gets higher. A block whose height did not change keeps whose it was.
    public static HomePlan Pull(HomePlan plan, HomeSeam seam, double by)
    {
        var (least, most) = Reach(plan, seam);
        by = Math.Clamp(by, least, most);
        if (Math.Abs(by) < Epsilon) return plan;
        var (line, at) = Find(plan, seam);
        var fit = plan.Fit;
        // Down or to the right the part before the gap grows, and those after it give.
        bool on = by > 0;
        int grows = on ? at : at + 1;
        int[] gives = on ? [.. Enumerable.Range(at + 1, line.Parts.Length - at - 1)] : [.. Enumerable.Range(0, at + 1).Reverse()];
        string[] keys = [.. line.Keys];
        return seam.Upright ? plan.With(plan.Root!.Change(keys, Wider)) : Pulled(plan, plan.Root!.Map(b => b with { High = plan.Boxes[b.Key].Height }).Change(keys, Higher));

        HomePart Wider(HomePart part, double _)
        {
            var row = (Row)part;
            var parts = row.Parts.ToArray();
            double[] tracks = [.. row.Tracks];
            double left = Math.Abs(by);
            parts[grows] = Widened(parts[grows], tracks[grows] += left, right: on, fit);
            foreach (int i in gives)
            {
                double give = Math.Min(left, tracks[i] - Slim(parts[i], fit));
                if (give <= 0) continue;
                parts[i] = Widened(parts[i], tracks[i] -= give, right: !on, fit);
                left -= give;
            }
            return row with { Parts = [.. parts], Tracks = [.. tracks] };
        }

        HomePart Higher(HomePart part, double wide)
        {
            var parts = ((Pile)part).Parts.ToArray();
            double left = Math.Abs(by);
            foreach (int i in gives)
            {
                double now = Need(parts[i], wide, fit), give = Math.Min(left, now - Least(parts[i], wide, fit));
                if (give <= 1e-9) continue;
                parts[i] = Sized(parts[i], wide, now - give, foot: !on, fit);
                left -= give;
            }
            parts[grows] = Sized(parts[grows], wide, Need(parts[grows], wide, fit) + Math.Abs(by), foot: on, fit);
            return (Pile)part with { Parts = [.. parts] };
        }
    }

    /// The plan after a height was pulled. Only a block whose height changed has a new one of its own; the others stay as they
    /// are drawn.
    private static HomePlan Pulled(HomePlan plan, HomePart tree)
    {
        tree = tree.Map(b =>
        {
            var (old, drawn) = (plan.Root!.Find(b.Key)!, plan.Boxes[b.Key].Height);
            return Near(b.High, drawn) ? b with { High = Math.Min(old.High, drawn), Own = old.Own }
                : b with { High = Math.Min(b.High, Most), Automatic = old.Own ? old.Automatic : drawn };
        });
        return Roomy(plan, tree);
    }

    /// That the home gets higher than its window is no reason for an automatic block to give way under the pointer.
    private static HomePlan Roomy(HomePlan plan, HomePart tree) =>
        plan.With(tree, plan.Room > 0 ? Math.Max(plan.Room, Need(tree, HomeGrid.Tracks, plan.Fit)) : 0);

    /// The blocks that end on the same line as `key` and cannot leave it alone: all feet of the row it ends.
    private static string[] Feet(HomePlan plan, string key)
    {
        var path = plan.Root!.PathTo([key])!;
        int i = path.Count - 1;
        while (i > 0 && (path[i - 1] is Row || ((Line)path[i - 1]).Parts[^1] == path[i])) i--;
        return [.. Ends(path[i], foot: true)];
    }

    /// How far the lower edge of a block can go by itself.
    public static (double Least, double Most) FootReach(HomePlan plan, string key)
    {
        double Gives(string k) => plan.Boxes[k] is var box ? box.Height - Least(plan.Root!.Find(k)!, box.Width, plan.Fit) : 0;
        return (Math.Min(0, -Feet(plan, key).Min(Gives)), Math.Max(0, Most - plan.Boxes[key].Height));
    }

    /// The plan with the lower edge of a block moved `by`. Only its own height changes and what stands under it goes along. At
    /// the foot of columns side by side the foot is one line: up, they all go together.
    public static HomePlan Foot(HomePlan plan, string key, double by)
    {
        var (least, most) = FootReach(plan, key);
        by = Math.Clamp(by, least, most);
        if (Math.Abs(by) < Epsilon) return plan;
        string[] line = by < 0 ? Feet(plan, key) : [key];
        return Pulled(plan, plan.Root!.Map(b =>
        {
            double drawn = plan.Boxes[b.Key].Height;
            if (!line.Contains(b.Key)) return b with { High = drawn };
            return b.Key == key || b.High > drawn + by ? b with { High = drawn + by, Own = true, Before = null } : b;
        }));
    }

    /// The plan with a block at its usual height again, which is automatic. The others stay as they are drawn.
    public static HomePlan Usual(HomePlan plan, string key)
    {
        double high = Tall(plan.Root!.Find(key)!, plan.Boxes[key].Width, plan.Fit);
        var next = Pulled(plan, plan.Root.Map(b => b with { High = b.Key == key ? high : plan.Boxes[b.Key].Height }));
        return next.With(Turned(next.Root!.Map(b => b.Key == key ? b with { High = high, Own = false, Automatic = null, Before = null, Open = null } : b), HomeGrid.Tracks, plan.Fit));
    }

    /// The plan with the heights that changed from `was` to `now`, where the same home stands in fewer columns.
    public static HomePlan Taking(this HomePlan plan, HomePlan was, HomePlan now) => now == was ? plan
        : Roomy(plan, plan.Root!.Map(b => was.Root!.Find(b.Key) is { } old && now.Root!.Find(b.Key) is { } next && (next.Own != old.Own || !Near(next.High, old.High))
            ? b with { High = next.High, Own = next.Own, Automatic = !next.Own ? null : b.Own ? b.Automatic : plan.Boxes[b.Key].Height, Before = null } : b));

    /// The side of a block: the shortest stretch of that line which can move without the rest of it, as a plan cut for it and the
    /// gap to pull there. Null: it is the edge of the home.
    public static (HomePlan Plan, HomeSeam Seam)? Side(HomePlan plan, string key, bool right)
    {
        var path = plan.Root!.PathTo([key])!;
        int depth = path.Count - 2, at = -1;
        for (; depth >= 0; depth--)
        {
            if (path[depth] is not Row over) continue;
            at = over.Parts.IndexOf(path[depth + 1]) - (right ? 0 : 1);
            if (at >= 0 && at < over.Parts.Length - 1) break;
        }
        if (depth < 0) return null;
        var row = (Row)path[depth];
        var (left, other, all, own) = (row.Parts[at], row.Parts[at + 1], plan.Bounds(row.Keys), plan.Boxes[key]);
        var both = Levels(left).Where(y => Levels(other).Any(o => Near(o, y))).ToArray();
        double top = both.Where(y => y <= own.Top + Epsilon).Max(), foot = both.Where(y => y >= own.Bottom - Epsilon).Min();
        if (Near(top, all.Top) && Near(foot, all.Bottom) || row.Group is not null) return (plan, Seam(left, other));

        // The two columns cut into bands at both ends of the stretch.
        List<double> cuts = [all.Top];
        foreach (double y in new[] { top, foot, all.Bottom })
            if (!Near(cuts[^1], y)) cuts.Add(y);
        var bands = new Pile([.. cuts.Skip(1).Select((y, i) => new Row([Band(left, cuts[i], y), Band(other, cuts[i], y)], [row.Tracks[at], row.Tracks[at + 1]]))]);
        var tree = Tidy(plan.Root!.Change([.. row.Keys], (part, _) => row.Parts.Length == 2 ? bands : row with
        {
            Parts = [.. row.Parts[..at], bands, .. row.Parts[(at + 2)..]],
            Tracks = [.. row.Tracks[..at], row.Tracks[at] + row.Tracks[at + 1], .. row.Tracks[(at + 2)..]],
        }));
        HomePart Inner(HomePart part, bool last) => part is Row { Group: null } inside ? inside.Parts[last ? ^1 : 0] : part;
        return (plan.With(tree).In(plan.Boxes), Seam(Inner(Band(left, top, foot), last: true), Inner(Band(other, top, foot), last: false)));

        IEnumerable<double> Levels(HomePart part) =>
            [all.Top, .. part is Pile { Group: null } pile ? pile.Parts.Skip(1).Select(p => plan.Bounds(p.Keys).Top) : [], all.Bottom];

        HomePart Band(HomePart part, double from, double to)
        {
            var on = ((Pile)part).Parts.Where(p => plan.Bounds(p.Keys).Top is var y && y > from - Epsilon && y < to - Epsilon).ToImmutableArray();
            return on.Length > 1 ? new Pile(on) : on[0];
        }

        HomeSeam Seam(HomePart before, HomePart after)
        {
            var box = plan.Bounds(after.Keys);
            return new HomeSeam(true, [.. before.Keys], [.. after.Keys], box with { Right = box.Left });
        }
    }

    /// The points where upright gaps and level ones meet, each with all of its gaps.
    public static List<(Point At, List<HomeSeam> Seams)> Crossings(IReadOnlyList<HomeSeam> seams)
    {
        List<(Point At, List<HomeSeam> Seams)> crossings = [];
        foreach (var upright in seams.Where(s => s.Upright))
            foreach (var level in seams.Where(s => !s.Upright))
            {
                var at = new Point(upright.Line.Left, level.Line.Top);
                if (at.Y < upright.Line.Top - Epsilon || at.Y > upright.Line.Bottom + Epsilon
                    || at.X < level.Line.Left - Epsilon || at.X > level.Line.Right + Epsilon) continue;
                int hit = crossings.FindIndex(c => Near(c.At.X, at.X) && Near(c.At.Y, at.Y));
                if (hit < 0) crossings.Add((at, [upright, level]));
                else crossings[hit].Seams.AddRange([.. new[] { upright, level }.Except(crossings[hit].Seams)]);
            }
        return crossings;
    }

    /// The plan with several gaps moved as one line, as far as all of them can go.
    public static HomePlan Pull(HomePlan plan, IReadOnlyList<HomeSeam> seams, double by)
    {
        var ends = seams.Select(s => Reach(plan, s)).ToArray();
        by = Math.Clamp(by, ends.Max(e => e.Least), ends.Min(e => e.Most));
        return seams.Aggregate(plan, (now, seam) => Pull(now, seam, by));
    }
}
