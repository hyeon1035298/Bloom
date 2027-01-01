using System;
using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePlanLayout;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// The parts of a home, found by their blocks, kept tidy and laid on the tracks there are.
internal static class HomePlanShape
{
    public static bool Near(double a, double b) => Math.Abs(a - b) < Epsilon;

    public static HomePart Map(this HomePart part, Func<Block, HomePart> change) => part is Line line
        ? line with { Parts = [.. line.Parts.Select(p => p.Map(change))] } : change((Block)part);

    /// The parts from the whole home down to the one that is just the blocks `keys`; null: they stand in no part by themselves.
    public static List<HomePart>? PathTo(this HomePart root, IReadOnlyCollection<string> keys)
    {
        List<HomePart> path = [];
        for (var part = root; ;)
        {
            path.Add(part);
            if (part.Is(keys)) return path;
            if (part is not Line line || line.Parts.FirstOrDefault(p => keys.All(p.Keys.Contains)) is not { } next) return null;
            part = next;
        }
    }

    /// The same with the part that is just the blocks `keys` changed; `change` gets it and its tracks.
    public static HomePart Change(this HomePart part, IReadOnlyCollection<string> keys, Func<HomePart, double, HomePart> change, double wide = HomeGrid.Tracks)
    {
        if (part.Is(keys)) return change(part, wide);
        return part switch
        {
            Row row => row with { Parts = [.. row.Parts.Select((p, i) => p.Change(keys, change, row.Tracks[i]))] },
            Pile pile => pile with { Parts = [.. pile.Parts.Select(p => p.Change(keys, change, wide))] },
            _ => part,
        };
    }

    /// No pile in a pile, no row in a row, none of a single part; a plate keeps its own, and one of a single block is none. Null:
    /// nothing is left. A null part is one taken out.
    public static HomePart? Tidy(HomePart? part) => part is Line line ? Tidy(line, [.. line.Parts.Select(Tidy)]) : part;

    public static HomePart? Tidy(Line line, IReadOnlyList<HomePart?> now)
    {
        List<HomePart> parts = [];
        List<double> tracks = [];
        for (int i = 0; i < now.Count; i++)
        {
            if (now[i] is not { } part) continue;
            double wide = line is Row row ? row.Tracks[i] : 0;
            if (part is Line { Group: null } inner && inner.GetType() == line.GetType())
            {
                parts.AddRange(inner.Parts);
                if (inner is Row own) tracks.AddRange(own.Tracks.Select(t => t * wide / own.Tracks.Sum()));
                continue;
            }
            parts.Add(part);
            tracks.Add(wide);
        }
        if (parts.Count > 1) return line is Row whole ? whole with { Parts = [.. parts], Tracks = [.. tracks] } : line with { Parts = [.. parts] };
        return parts.Count == 0 ? null : parts[0] is Line last ? last with { Group = last.Group ?? line.Group } : parts[0];
    }

    /// The part without the outer strips of blocks that are not at that edge of the home. `left` and `right`: whether the part is.
    public static HomePart Outer(HomePart part, bool left = true, bool right = true) => part switch
    {
        Row row => row with { Parts = [.. row.Parts.Select((p, i) => Outer(p, left && i == 0, right && i == row.Parts.Length - 1))] },
        Pile pile => pile with { Parts = [.. pile.Parts.Select(p => Outer(p, left, right))] },
        Block b => b with { LeftStrip = left ? b.LeftStrip : 0, RightStrip = right ? b.RightStrip : 0 },
        _ => part,
    };

    /// `wish` scaled to `total` tracks, none under its `least`; in whole tracks where that goes, unless `fine`. Null: there are
    /// not enough.
    public static double[]? Share(IReadOnlyList<double> wish, IReadOnlyList<double> least, double total, bool fine = false)
    {
        if (least.Sum() > total + Epsilon) return null;
        double[] got = [.. wish];
        var held = new bool[got.Length];
        for (bool again = true; again;)
        {
            again = false;
            double free = total, all = 0;
            for (int i = 0; i < got.Length; i++)
                if (held[i]) free -= got[i];
                else all += wish[i];
            for (int i = 0; i < got.Length; i++)
                if (!held[i]) got[i] = wish[i] * free / all;
            for (int i = 0; i < got.Length; i++)
                if (!held[i] && got[i] < least[i] - 1e-9)
                {
                    held[i] = again = true;
                    got[i] = least[i];
                }
        }
        double[] floor = [.. least.Select(v => Math.Ceiling(v - Epsilon))];
        if (fine || !Near(total, Math.Round(total)) || floor.Sum() > total + Epsilon) return got;
        double[] whole = [.. got.Select((v, i) => Math.Max(floor[i], Math.Floor(v + Epsilon)))];
        for (int left = (int)Math.Round(total - whole.Sum()); left != 0; left -= Math.Sign(left))
        {
            int best = -1;
            for (int i = 0; i < whole.Length; i++)
            {
                if (left < 0 && whole[i] <= floor[i]) continue;
                if (best < 0 || (got[i] - whole[i]) * left > (got[best] - whole[best]) * left) best = i;
            }
            whole[best] += Math.Sign(left);
        }
        return whole;
    }

    /// The part on `wide` tracks. Rows that already fit stay as they are, and a column that is too narrow borrows only what it
    /// lacks. Null: it needs more.
    public static HomePart? Fit(HomePart part, double wide, HomeFit fit)
    {
        if (part is not Line line) return Slim(part, fit) <= wide + Epsilon ? part : null;
        IReadOnlyList<double>? tracks = null;
        if (line is Row row)
        {
            double[] least = [.. row.Parts.Select(p => Slim(p, fit))];
            bool full = Near(row.Tracks.Sum(), wide);
            tracks = full && row.Tracks.Select((t, i) => t >= least[i] - Epsilon).All(fits => fits) ? row.Tracks
                : Share(row.Tracks, least, wide, fine: full && !row.Tracks.All(t => Near(t, Math.Round(t))));
            if (tracks is null) return null;
        }
        List<HomePart> parts = [];
        for (int i = 0; i < line.Parts.Length; i++)
        {
            if (Fit(line.Parts[i], tracks?[i] ?? wide, fit) is not { } next) return null;
            parts.Add(next);
        }
        return line is Row old ? old with { Parts = [.. parts], Tracks = [.. tracks!] } : line with { Parts = [.. parts] };
    }
}
