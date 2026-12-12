using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// The vertices a line or an area edge is drawn through.
internal static class ChartPolyline
{
    /// `points` as they are for a linear line; for a step line each point after the first is reached by going across to
    /// its x at the previous height and then up or down.
    public static List<ChartPoint> Expand(IReadOnlyList<ChartPoint> points, bool step)
    {
        var vertices = new List<ChartPoint>();
        if (points.Count == 0) return vertices;
        vertices.Add(points[0]);
        for (int i = 1; i < points.Count; i++)
        {
            if (step) vertices.Add(new ChartPoint(points[i].X, points[i - 1].Y));
            vertices.Add(points[i]);
        }
        return vertices;
    }
}
