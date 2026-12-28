using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Core;

/// A block or group in the hand, and moved by a key. Aim on the home as it is seen, but always put the blocks into the
/// home as it was when they were taken. Passing over another place leaves no trace.
internal static class HomeCarry
{
    public static HomePage? To(HomePage from, HomePage now, string held, Point p, HomeFit window) =>
        To(from, now, [held], p, window);

    /// The pointer is at `p` from the upper left corner of the first block. Null: keep what is seen.
    public static HomePage? To(HomePage from, HomePage now, IReadOnlyCollection<string> held, Point p, HomeFit window)
    {
        if (held.Count == 0) return null;
        if (from.Places.Count == 0) return held.Count == 1 && now.Places.Count == 0 ? HomeAdding.Anywhere(from, held.First(), window) : null;
        if (!from.Same(now) && HomeAim.Over(window.Frame(from), held, p)) return from;
        if (now.Tree is not { } tree) return null;
        if (Aimed(from, now, held, p, window) is not { } next || next.Same(now)) return null;
        // The pointer must still say the same once the place is shown, or two places take turns under a hand at rest.
        // On a folded home a change moves all that stands under it; there only the way back rules it out.
        return Aimed(from, next, held, p, window) is { } then && !then.Same(next) && (!window.Folds(tree) || then.Same(now)) ? null : next;
    }

    private static HomePage? Aimed(HomePage from, HomePage now, IReadOnlyCollection<string> held, Point p, HomeFit window)
    {
        var seen = window.Frame(now);
        foreach (var to in HomeAim.At(seen, p, held))
            if (Put(from, now, held, seen, to, p, window) is { } next) return next;
        return null;
    }

    public static HomePage? Step(HomePage page, string held, HomeSide side, HomeFit window) =>
        Step(page, [held], side, window);

    /// One step to `side`; null: at the end there.
    public static HomePage? Step(HomePage page, IReadOnlyCollection<string> held, HomeSide side, HomeFit window)
    {
        if (held.Count == 0 || held.Any(k => page[k] is null)) return null;
        var seen = window.Frame(page);
        Rect own = Rect.Empty;
        foreach (string key in held) own.Union(seen.BoxOf(key));
        foreach (var to in HomeAim.Toward(seen, held, side))
            if (Put(page, page, held, seen, to, new Point(own.Left + own.Width / 2, own.Top + own.Height / 2), window) is { } next) return next;
        return null;
    }

    private static HomePage? Put(HomePage from, HomePage now, IReadOnlyCollection<string> held, HomeFrame seen, HomeTarget to, Point p, HomeFit window)
    {
        var tree = from.Tree!;
        var fit = window.Editing(from);
        bool folded = window.Folds(now.Tree!);
        if (!ReferenceEquals(from, now) || folded)
        {
            if (HomeAim.Kept(seen, tree, to, p, folded, held) is not { } original) return null;
            to = original;
        }

        if (held.Count == 1)
        {
            string key = held.First();
            if (from[key] is not { } place) return HomeAdding.At(from, key, to, fit);
            return HomeMoves.Move(tree, key, to, fit.Needs, place.W) is { } moved ? from.After(moved, fit) : null;
        }

        if (HomeGroups.Bounds(from, held) is not { } box) return null;
        var group = HomeCut.Tree([.. from.Places.Where(x => held.Contains(x.Key))], box.X, box.End)!;
        int wide = Math.Max(box.End - box.X, HomeWidths.Least(group, fit.Needs));
        if (HomeMoves.Move(tree, group, to, fit.Needs, wide) is not { } together) return null;
        // A group has its own height, not the sum of all its blocks. Keep every internal seam in place while moving it.
        var next = from.After(together, fit, from.Places, held.ToHashSet(), false, out _)?.Rest(fit);
        return next is not null && HomeGroups.Bounds(next, held) is { } there && there.High == box.High
            && held.All(k => next[k]?.H == from[k]?.H) ? next : null;
    }
}
