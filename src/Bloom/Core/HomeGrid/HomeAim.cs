using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// What a hand says of the block it moves: where the pointer is on the home as it is seen, or an arrow key.
internal static class HomeAim
{
    /// How near the gap between two blocks counts as in it, and the outer part of a block that means beside it.
    private const double Near = HomeLine.Near, Side = 0.2, SideMost = 72;

    /// The places block `held` could go to with the pointer at `p`, the first that has room for it is taken; none: it stays
    /// where it is seen. `home`: as it is seen now, the open place of the block held among it.
    /// Over the middle of a block the place is kept open until the hand has waited there (`ready`).
    public static IReadOnlyList<HomeTarget> At(HomeFrame home, Point p, string held, bool ready = false) => At(home, p, [held], ready);

    public static IReadOnlyList<HomeTarget> At(HomeFrame home, Point p, IReadOnlyCollection<string> held, bool ready = false)
    {
        if (held.Count == 0 || held.Count > 1 && Over(home, held, p)) return [];
        if (p.Y < home.Box.Top - Near) return [new(HomeSide.Above, [])];
        if (p.Y > home.Box.Bottom + Near) return [new(HomeSide.Below, [])];
        var frame = home;
        List<int> path = [];
        while (frame.Node is HomeTree.Group group)
        {
            bool pile = group is HomeTree.Pile;
            double at = pile ? p.Y : p.X;
            int on = frame.Parts.Count - 1;
            for (int i = 0; i < frame.Parts.Count - 1; i++)
            {
                var (one, next) = (frame.Parts[i], frame.Parts[i + 1]);
                double end = pile ? one.Box.Bottom : one.Box.Right, gap = end + HomeGrid.Gap / 2;
                if (Math.Abs(at - gap) <= Near)
                {
                    if (Is(one, held) || Is(next, held)) return [];
                    if (pile) return [new(HomeSide.Below, [.. path, i])];
                    // a column of its own between the two; with no room for one, over or under the nearer one
                    var (beside, side) = at <= gap ? (one, i) : (next, i + 1);
                    return beside.Node is HomeTree.Block
                        ? [new(HomeSide.Right, [.. path, i]), new(Half(beside, p), [.. path, side])]
                        : [new(HomeSide.Right, [.. path, i])];
                }
                if (at > end) continue;
                on = i;
                break;
            }
            path.Add(on);
            frame = frame.Parts[on];
        }
        if (Is(frame, held)) return [];
        int[] there = [.. path];
        var box = frame.Box;
        if (held.Count == 1 && frame.Node is HomeTree.Block { Key: not HomeSizing.Free } && box.Height >= HomeGrid.High(3)
            && Math.Abs(p.X - box.Left - box.Width / 2) <= box.Width * (0.5 - Side)
            && Math.Abs(p.Y - box.Top - box.Height / 2) <= box.Height / 6)
            return ready ? [new(HomeSide.On, there)] : [];
        double outer = Math.Min(Side * frame.Box.Width, SideMost);
        HomeTarget upright = new(Half(frame, p), there);
        return p.X < frame.Box.Left + outer ? [new(HomeSide.Left, there), upright]
            : p.X > frame.Box.Right - outer ? [new(HomeSide.Right, there), upright]
            : [upright];
    }

    private static bool Is(HomeFrame frame, IReadOnlyCollection<string> held) => frame.Node is HomeTree.Block block && held.Contains(block.Key);

    public static bool Over(HomeFrame frame, IReadOnlyCollection<string> held, Point p)
    {
        if (frame.Node is HomeTree.Block)
        {
            var box = frame.Box;
            if (held.Count > 1) box.Inflate(HomeGrid.Gap / 2, HomeGrid.Gap / 2);
            return Is(frame, held) && box.Contains(p);
        }
        foreach (var part in frame.Parts)
            if (Over(part, held, p)) return true;
        return false;
    }

    private static HomeSide Half(HomeFrame frame, Point p) => p.Y < frame.Box.Top + frame.Box.Height / 2 ? HomeSide.Above : HomeSide.Below;

    /// How far a box is from a point: up and down first, then to the box's middle across.
    private static (double, double) Off(Rect box, Point p) => (Math.Max(0, Math.Max(box.Top - p.Y, p.Y - box.Bottom)), Math.Abs(box.Left + box.Width / 2 - p.X));

    /// Find a target of the preview on the starting tree, by its blocks, else by the nearest block outside the hand.
    /// A folded view takes no new columns the hand cannot see.
    public static HomeTarget? Kept(HomeFrame seen, HomeTree kept, HomeTarget to, Point p, bool folded, IReadOnlyCollection<string> held)
    {
        if (to.Path.Length == 0) return to;
        var there = seen.At(to.Path);
        if (kept.PathTo([.. there.Node.Keys]) is { } path)
            return new(!folded || to.Upright || to.Side == HomeSide.On ? to.Side : Half(there, p), path);
        var near = there.Blocks(to.Path).Where(b => !Is(b.Frame, held)).OrderBy(b => Off(b.Frame.Box, p)).FirstOrDefault().Frame;
        if (near is null || kept.PathTo(((HomeTree.Block)near.Node).Key) is not { } at) return null;
        return new(folded ? Half(near, p) : to.Side, at);
    }

    /// Where an arrow key takes block `held`: past what stands on that side of it in its pile, out of the row it stands in,
    /// or over or under the nearest block of the column beside it. At the home's own end it gets a line of its own there; none: it has it.
    public static IReadOnlyList<HomeTarget> Toward(HomeFrame home, string held, HomeSide side)
    {
        if (side == HomeSide.On || home.Node.PathTo(held) is not { Length: > 0 } path) return [];
        bool upright = side is HomeSide.Above or HomeSide.Below;
        int step = side is HomeSide.Above or HomeSide.Left ? -1 : 1;
        for (int depth = path.Length - 1; depth >= 0; depth--)
        {
            var over = home.At(path[..depth]);
            if (over.Node is HomeTree.Pile != upright) continue;
            int next = path[depth] + step;
            if (next < 0 || next >= over.Parts.Count) continue;
            if (upright) return [new(side, [.. path[..depth], depth == path.Length - 1 ? next : path[depth]])];
            Rect own = home.At(path).Box;
            Point middle = new(own.Left + own.Width / 2, own.Top + own.Height / 2);
            var there = over.Parts[next].Blocks([.. path[..depth], next]).MinBy(b => Off(b.Frame.Box, middle));
            return [new(Half(there.Frame, middle), there.Path)];
        }
        // nothing on that side: a line of its own along the whole home, or beside what stands next to it in the pile
        if (upright) return path.Length == 1 && home.Node is HomeTree.Pile ? [] : [new(side, [])];
        if (path.Length == 1 && home.Node is HomeTree.Pile pile)
            return path[0] + 1 < pile.Parts.Count ? [new(side, [path[0] + 1])] : [new(side, [path[0] - 1])];
        return path.Length == 1 ? [] : [new(side, [])];
    }

    /// A group can cross a cut of the tree. Take the nearest block just beyond the group's edge, not beyond one member.
    public static IReadOnlyList<HomeTarget> Toward(HomeFrame home, IReadOnlyCollection<string> held, HomeSide side)
    {
        if (held.Count == 1) return Toward(home, held.First(), side);
        Rect box = Rect.Empty;
        foreach (string key in held) box.Union(home.BoxOf(key));
        if (box.IsEmpty) return [];
        Point middle = new(box.Left + box.Width / 2, box.Top + box.Height / 2);
        bool Beside(Rect r) => side switch
        {
            HomeSide.Above => r.Bottom < box.Top && r.Left < box.Right && r.Right > box.Left,
            HomeSide.Below => r.Top > box.Bottom && r.Left < box.Right && r.Right > box.Left,
            HomeSide.Left => r.Right < box.Left && r.Top < box.Bottom && r.Bottom > box.Top,
            HomeSide.Right => r.Left > box.Right && r.Top < box.Bottom && r.Bottom > box.Top,
            _ => false,
        };
        var near = home.Blocks([]).Where(b => Beside(b.Frame.Box)).OrderBy(b => Off(b.Frame.Box, middle)).FirstOrDefault();
        if (near.Frame is null) return [];
        return [new(side is HomeSide.Left or HomeSide.Right ? Half(near.Frame, middle) : side, near.Path)];
    }
}
