using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ui;

/// Where an arrow key goes among the home's blocks as they stand (홈 편집): to the nearest one on that side, first of those
/// it faces, so that ↓ goes down a column to its end. Past the last one it comes round to the other end.
internal static class HomeWalk
{
    /// How much two neighbours may overlap and still be one after the other.
    private const double Slack = 1;

    /// How much farther than it is something off to the side counts.
    private const double Aside = 2;

    /// From box `at`, one step along `dx` or `dy` (-1 or 1; the other is 0).
    public static int Step(IReadOnlyList<Rect> boxes, int at, int dx, int dy)
    {
        if (at < 0 || at >= boxes.Count) return at;
        return Nearest(boxes, at, dx, dy, boxes[at]) ?? Round(boxes, at, dx, dy) ?? at;
    }

    private static int? Nearest(IReadOnlyList<Rect> boxes, int at, int dx, int dy, Rect from)
    {
        int? best = null;
        double least = double.MaxValue;
        bool facing = false;
        for (int i = 0; i < boxes.Count; i++)
        {
            if (i == at) continue;
            var to = boxes[i];
            double ahead = dx > 0 ? to.Left - from.Right : dx < 0 ? from.Left - to.Right : dy > 0 ? to.Top - from.Bottom : from.Top - to.Bottom;
            if (ahead < -Slack) continue;
            double beside = dx != 0 ? Apart(from.Top, from.Bottom, to.Top, to.Bottom) : Apart(from.Left, from.Right, to.Left, to.Right);
            bool faces = beside < 0;
            if (facing && !faces) continue;
            double middle = dx != 0 ? Math.Abs(Middle(from.Top, from.Bottom) - Middle(to.Top, to.Bottom)) : Math.Abs(Middle(from.Left, from.Right) - Middle(to.Left, to.Right));
            // among those it faces the nearest line first and in it the one most opposite; else whatever is nearest
            double far = faces ? ahead * boxes.Count + middle / 100 : Math.Max(0, ahead) + Aside * Math.Max(0, beside);
            if (faces == facing && far >= least) continue;
            (best, least, facing) = (i, far, faces);
        }
        return best;
    }

    /// From past the other end, on the line `at` is on.
    private static int? Round(IReadOnlyList<Rect> boxes, int at, int dx, int dy)
    {
        var all = Rect.Empty;
        foreach (var b in boxes) all.Union(b);
        var from = boxes[at];
        if (dx > 0) from.X = all.Left - from.Width - Slack;
        else if (dx < 0) from.X = all.Right + Slack;
        else if (dy > 0) from.Y = all.Top - from.Height - Slack;
        else from.Y = all.Bottom + Slack;
        return Nearest(boxes, at, dx, dy, from);
    }

    /// How far apart two stretches are; below 0 they overlap.
    private static double Apart(double from, double to, double otherFrom, double otherTo) => Math.Max(otherFrom - to, from - otherTo);

    private static double Middle(double from, double to) => (from + to) / 2;
}
