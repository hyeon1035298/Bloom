using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ui;

/// Artboards of different proportions laid in rows as wide as each other, each row's artboards as tall as each other, in
/// their order: a sheet with no ragged edge.
internal static class StudioRows
{
    /// Where each of the artboards (their width over their height) lies on a sheet `wide` wide with `beside` between two
    /// and `above` over each row for the names: its left, top and width. The number of rows is the one that shows the
    /// artboards largest in a room of the proportion `room`.
    public static IReadOnlyList<(double X, double Y, double Width)> Lay(IReadOnlyList<double> shapes, double wide, double beside, double above, double room)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        if (shapes.Count == 0) return [];
        List<(double X, double Y, double Width)>? best = null;
        double largest = 0;
        for (int rows = 1; rows <= shapes.Count; rows++)
        {
            var laid = Place(shapes, Split(shapes, rows), wide, beside, above, out double tall);
            double zoom = Math.Min(room / wide, 1 / tall), shown = zoom * zoom * laid.Zip(shapes, (at, shape) => at.Width * at.Width / shape).Sum();
            if (shown <= largest) continue;
            (largest, best) = (shown, laid);
        }
        return best!;
    }

    private static List<(double X, double Y, double Width)> Place(IReadOnlyList<double> shapes, List<int> starts, double wide, double beside, double above, out double tall)
    {
        var laid = new List<(double, double, double)>();
        tall = 0;
        for (int r = 0; r < starts.Count; r++)
        {
            int from = starts[r], to = r + 1 < starts.Count ? starts[r + 1] : shapes.Count;
            double height = (wide - beside * (to - from - 1)) / shapes.Skip(from).Take(to - from).Sum(), x = 0;
            if (r > 0) tall += above;
            for (int i = from; i < to; i++)
            {
                laid.Add((x, tall, height * shapes[i]));
                x += height * shapes[i] + beside;
            }
            tall += height;
        }
        return laid;
    }

    /// Where each of `rows` rows starts, so the rows are as near as can be to the same height (the sums of their shapes
    /// near the mean).
    private static List<int> Split(IReadOnlyList<double> shapes, int rows)
    {
        int n = shapes.Count;
        double mean = shapes.Sum() / rows;
        var cost = new double[rows + 1, n + 1];
        var from = new int[rows + 1, n + 1];
        for (int r = 0; r <= rows; r++)
            for (int i = 0; i <= n; i++) cost[r, i] = double.PositiveInfinity;
        cost[0, 0] = 0;
        for (int r = 1; r <= rows; r++)
            for (int i = r; i <= n; i++)
            {
                double sum = 0;
                for (int j = i - 1; j >= r - 1; j--)
                {
                    sum += shapes[j];
                    double c = cost[r - 1, j] + (sum - mean) * (sum - mean);
                    if (c < cost[r, i]) (cost[r, i], from[r, i]) = (c, j);
                }
            }
        var starts = new List<int>();
        for (int r = rows, i = n; r > 0; r--)
        {
            i = from[r, i];
            starts.Insert(0, i);
        }
        return starts;
    }
}
