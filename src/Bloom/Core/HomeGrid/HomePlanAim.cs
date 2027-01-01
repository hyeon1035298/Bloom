using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// What the pointer means by a place on the home that is shown while something is held. Points are in the measures of HomeBox:
/// tracks across and dip down, the gaps shared between the blocks on both sides of them.
internal static class HomePlanAim
{
    /// How near a line counts as on it, and how far in the line that suits what is held reaches, in dip.
    private const double Band = 14, Far = 40;

    /// How much of a block's side counts as beside it: this part of its width, between so many dip.
    private const double Beside = .2, BesideLeast = 28, BesideMost = 72;

    /// The middle of a block, where what is held would go on top of it: so much of it and at most so many dip each way.
    private const double MiddleWide = .16, MiddleWideMost = 84, MiddleHigh = .14, MiddleHighMost = 34;

    /// A line at least this part as long as what is held suits it.
    private const double Suits = .8;

    /// In its own place, how far past the middle of a neighbour it has to go to pass it, and how far it has to go to mean a line
    /// at the edge of that place.
    private const double Past = 6, Meant = 12;

    private readonly record struct Edge(IReadOnlyList<string> Keys, double Long);

    /// The parts that end at `side` of block `key`, the shortest first: the block, then what it is the edge of.
    private static List<Edge> Edges(HomePlan shown, HomeHeld held, string key, HomeSide side)
    {
        bool beside = side is HomeSide.Left or HomeSide.Right, after = side is HomeSide.Right or HomeSide.Below;
        var path = shown.Root!.PathTo([key])!;
        List<Edge> edges = [];
        for (int i = path.Count - 1; ; i--)
        {
            string[] keys = [.. path[i].Keys.Except(held.Keys)];
            if (path[i].Group is not null) edges.Clear(); // along its outline a plate is one block
            if (keys.Length > 0) Add(keys, old: false);
            if (i == 0) break;
            var over = (Line)path[i - 1];
            int at = over.Parts.IndexOf(path[i]);
            if (over is Row == beside && (after ? at < over.Parts.Length - 1 : at > 0)) break;
        }
        // The parts it stood beside may be no part any more. At their edge it can still go back.
        foreach (var old in held.Old)
            if (old.Side == side && old.Keys.Contains(key) && Math.Abs(At(shown.Boxes[key]) - At(shown.Bounds(old.Keys))) < Epsilon) Add(old.Keys, old: true);
        return [.. edges.OrderBy(e => e.Long)];

        double At(HomeBox box) => after ? box.End(beside) : box.Start(beside);

        void Add(IReadOnlyList<string> keys, bool old)
        {
            var box = shown.Bounds(keys);
            Edge edge = new(keys, beside ? box.Height : box.Width * shown.Fit.Track);
            int twin = edges.FindIndex(e => Math.Abs(e.Long - edge.Long) < Epsilon);
            if (twin < 0) edges.Add(edge);
            else if (old) edges[twin] = edge;
        }
    }

    /// Which of the `edges` at one side of a block is meant `off` dip from it: on the line the longest, further in the shorter
    /// ones one by one, and from there on just the block's own. The first that is about as `size` as what is held reaches further
    /// in than the others, so a wide block finds a wide line easily and can still go into a narrow column. `deep`: how far in
    /// there is room for all this.
    private static int EdgeAt(List<Edge> edges, double size, double off, double deep)
    {
        int last = edges.Count - 1, suits = edges.FindIndex(e => e.Long >= size * Suits - Epsilon), i = last;
        for (double end = 0; i > 0; i--)
        {
            end += i == (suits < 0 ? last : suits) ? Math.Max(Band, Math.Min(Far, deep - Band * last)) : Band;
            if (off < end) break;
        }
        return i;
    }

    /// What is meant at `p`; null: to stay. `from`: where the pointer was when what is held lay in the place it has now. `half`: the
    /// one that counts, above or below, where the middle of a block does not mean the block itself.
    public static HomeLanding? At(HomePlan shown, HomeHeld held, Point p, Point from, HomeSide? half = null)
    {
        if (shown.Root is null) return new HomeLanding(HomeSide.Below, []);
        double track = shown.Fit.Track;
        double x = Math.Clamp(p.X, Epsilon, HomeGrid.Tracks - Epsilon), y = Math.Clamp(p.Y, Epsilon, shown.High - Epsilon);
        string? key = shown.Root.Keys.FirstOrDefault(k => shown.Boxes[k] is var b && x >= b.Left && x < b.Right && y >= b.Top && y < b.Bottom);
        if (key is null) return null;
        bool own = held.Keys.Contains(key);
        var box = own ? shown.Bounds(held.Keys) : shown.Boxes[key];
        double left = (p.X - box.Left) * track, right = (box.Right - p.X) * track, above = p.Y - box.Top, below = box.Bottom - p.Y;
        if (own) return Passed(shown, held, p, from) ?? Rim(shown, held, key, [(HomeSide.Left, left, (from.X - p.X) * track), (HomeSide.Right, right, (p.X - from.X) * track),
            (HomeSide.Above, above, from.Y - p.Y), (HomeSide.Below, below, p.Y - from.Y)]);

        double wide = box.Width * track, high = box.Height;
        double middleWide = Math.Min(wide * MiddleWide, MiddleWideMost), middleHigh = Math.Min(high * MiddleHigh, MiddleHighMost);
        if (half is null && held.Part is Block && Math.Abs(left - wide / 2) < middleWide && Math.Abs(above - high / 2) < middleHigh) return new HomeLanding(HomeSide.On, [key]);
        double outer = Math.Clamp(wide * Beside, BesideLeast, BesideMost), across = Math.Min(left, right), down = Math.Min(above, below);
        var upright = half ?? (above < below ? HomeSide.Above : HomeSide.Below);
        if (across < outer && !(down < Band && down < across) && Room(left < right ? HomeSide.Left : HomeSide.Right, held.Size.Height, across, outer) is { } side) return side;
        return Room(upright, held.Size.Width * track, upright == HomeSide.Above ? above : below, half is null ? high / 2 - middleHigh : high / 2);

        // The line that is meant, or the next longer one with room for what is held.
        HomeLanding? Room(HomeSide side, double size, double off, double deep)
        {
            var edges = Edges(shown, held, key, side);
            for (int i = edges.Count == 0 ? 0 : EdgeAt(edges, size, off, deep); i < edges.Count; i++)
                if (new HomeLanding(side, edges[i].Keys) is var to && held.Land(to) is not null) return to;
            return null;
        }
    }

    /// In its own place what is held passes its neighbour once it has gone half the neighbour's size towards it. A high block
    /// then need not be carried through its own place, and what the pointer was heading for does not run away from it.
    private static HomeLanding? Passed(HomePlan shown, HomeHeld held, Point p, Point from)
    {
        if (shown.Root!.PathTo(held.Keys) is not { Count: > 1 } path) return null;
        var over = (Line)path[^2];
        double gone = over is Row ? (p.X - from.X) * shown.Fit.Track : p.Y - from.Y;
        int next = over.Parts.IndexOf(path[^1]) + Math.Sign(gone);
        if (gone == 0 || next < 0 || next >= over.Parts.Length) return null;
        string[] keys = [.. over.Parts[next].Keys];
        var box = shown.Bounds(keys);
        if (Math.Abs(gone) < (over is Row ? box.Width * shown.Fit.Track : box.Height) / 2 + Past) return null;
        var side = over is Row ? gone > 0 ? HomeSide.Right : HomeSide.Left : gone > 0 ? HomeSide.Below : HomeSide.Above;
        var to = new HomeLanding(side, keys) { Passing = true };
        return held.Land(to) is null ? null : to;
    }

    /// At the edge of its own place, moved towards it, what is held goes on to the longer lines that run there. `sides`: how far
    /// it is to each side, and how far the pointer has gone that way.
    private static HomeLanding? Rim(HomePlan shown, HomeHeld held, string key, (HomeSide Side, double Off, double Gone)[] sides)
    {
        foreach (var (side, off, gone) in sides.OrderBy(s => s.Off))
        {
            if (gone < Meant) continue;
            bool beside = side is HomeSide.Left or HomeSide.Right;
            double own = sides.Where(s => s.Side is HomeSide.Left or HomeSide.Right ? !beside : beside).Sum(s => s.Off);
            var longer = Edges(shown, held, key, side).FindAll(e => e.Long > own + .001);
            int step = Math.Max(0, (int)Math.Floor(off / Band));
            if (step < longer.Count && new HomeLanding(side, longer[^(step + 1)].Keys) is var to && held.Land(to) is not null) return to;
        }
        return null;
    }

    /// The home for the pointer at `p`, let go, and where the pointer lies in it; null: to stay. For a place on top of a block it is
    /// the one that is shown. A place from which the same pointer would send the block straight back to where it is now is not
    /// taken, so nothing swings between two places.
    public static (HomePlan Home, HomeLanding To, Point From)? Seek(HomePlan shown, HomeHeld held, Point p, Point from)
    {
        if (At(shown, held, p, from) is not { } to) return null;
        if (to.Side == HomeSide.On) return (shown, to, from);
        if (Go(shown, held, p, from, to) is not { } next) return null;
        if (At(next.Home, held, p, next.From) is { Side: not HomeSide.On } back && held.Land(back)!.Stands(shown.Boxes)) return null;
        return next;
    }

    /// The same for a hand that lets go on its way at `p`, in the middle of block `key`: it had no time to mean the block, so the half
    /// it is in counts, and the other one where that changes nothing.
    public static (HomePlan Home, HomeLanding To, Point From)? Beyond(HomePlan shown, HomeHeld held, Point p, Point from, string key)
    {
        var box = shown.Boxes[key];
        HomeSide[] halves = p.Y - box.Top < box.Bottom - p.Y ? [HomeSide.Above, HomeSide.Below] : [HomeSide.Below, HomeSide.Above];
        foreach (var half in halves)
            if (At(shown, held, p, from, half) is { } to && Go(shown, held, p, from, to) is { } next) return next;
        return null;
    }

    /// The home with what is held at `to`, and where the pointer lies in it; null: it is the one that is shown.
    private static (HomePlan Home, HomeLanding To, Point From)? Go(HomePlan shown, HomeHeld held, Point p, Point from, HomeLanding to)
    {
        var home = held.Land(to)!.Settle();
        if (home.Stands(shown.Boxes)) return null;
        var slot = home.Bounds(held.Keys);
        var at = p;
        if (to.Passing && shown.Bounds(held.Keys) is var old) at = new Point(from.X + slot.Left - old.Left, from.Y + slot.Top - old.Top);
        return (home, to, new Point(Math.Clamp(at.X, slot.Left, slot.Right), Math.Clamp(at.Y, slot.Top, slot.Bottom)));
    }
}
