using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// Where the arrow keys go among boxes laid out in lines, whatever groups they stand in (the window layout's places).
internal static class PlaceWalk
{
    /// From box `at`, `dx` along its line (then on into the next one) or `dy` lines up or down, to the box there whose
    /// middle is nearest. One step past an end comes round to the other.
    public static int Step(IReadOnlyList<Rect> boxes, int at, int dx, int dy)
    {
        if (at < 0 || at >= boxes.Count) return at;
        var lines = Lines(boxes);
        if (dx != 0)
        {
            var order = lines.SelectMany(l => l).ToList();
            return order[((order.IndexOf(at) + dx) % order.Count + order.Count) % order.Count];
        }
        int line = lines.FindIndex(l => l.Contains(at));
        var to = lines[((line + dy) % lines.Count + lines.Count) % lines.Count];
        double x = Middle(boxes[at]);
        return to.MinBy(i => Math.Abs(Middle(boxes[i]) - x));
    }

    /// The boxes line by line, each from left to right: one stands in a line whose first box's upper half it starts in.
    private static List<List<int>> Lines(IReadOnlyList<Rect> boxes)
    {
        var lines = new List<List<int>>();
        foreach (int i in Enumerable.Range(0, boxes.Count).OrderBy(i => boxes[i].Top))
        {
            if (lines.Count > 0 && boxes[lines[^1][0]] is var first && boxes[i].Top < first.Top + first.Height / 2) lines[^1].Add(i);
            else lines.Add([i]);
        }
        foreach (var l in lines) l.Sort((a, b) => boxes[a].Left.CompareTo(boxes[b].Left));
        return lines;
    }

    private static double Middle(Rect r) => r.Left + r.Width / 2;
}
