using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Bloom.Board.Core;

/// A named area cards sit in.
internal sealed class BoardFrame : IBoardEntity
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public double X { get; set; }

    public double Y { get; set; }

    public double W { get; set; }

    public double H { get; set; }

    public string? ColorTag { get; set; }

    public bool ShowPaletteStrip { get; set; }

    public long CreatedAt { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<StrokeTool>))]
internal enum StrokeTool
{
    Pen,
    Highlighter,
    Line,
    Arrow,
    Rect,
    Ellipse,
}

/// A point of a stroke in board coordinates, with the pen pressure (0–1).
internal readonly record struct StrokePoint(double X, double Y, double P);

/// A pen or shape stroke, optionally stuck to a card so it moves with it.
internal sealed class BoardStroke : IBoardEntity
{
    /// How far (in pressure) a point may stray from the line between the points kept around it before it is kept too.
    public const double PressureTolerance = 0.1;

    public string Id { get; set; } = "";

    public StrokeTool Tool { get; set; }

    public string ColorHex { get; set; } = "#000000";

    public double Width { get; set; } = 2;

    public double Opacity { get; set; } = 1;

    public List<StrokePoint> Points { get; set; } = [];

    public string? AttachedToItemId { get; set; }

    public long CreatedAt { get; set; }

    /// A copy with the points thinned (Ramer–Douglas–Peucker, `epsilon` in board units); the points kept keep their
    /// pressure, and a point where the pressure turns is kept even on a straight run. Everything else is copied as is.
    public BoardStroke Simplify(double epsilon) => new()
    {
        Id = Id,
        Tool = Tool,
        ColorHex = ColorHex,
        Width = Width,
        Opacity = Opacity,
        Points = SimplifyPoints(Points, epsilon),
        AttachedToItemId = AttachedToItemId,
        CreatedAt = CreatedAt,
    };

    /// Ramer–Douglas–Peucker over (x, y), keeping the first and last point and any point whose pressure strays more
    /// than `pressureTolerance` from the pressure interpolated between its neighbours that are kept.
    public static List<StrokePoint> SimplifyPoints(IReadOnlyList<StrokePoint> points, double epsilon, double pressureTolerance = PressureTolerance)
    {
        ArgumentNullException.ThrowIfNull(points);
        int n = points.Count;
        var result = new List<StrokePoint>(n);
        if (n <= 2 || !(epsilon > 0))
        {
            for (int i = 0; i < n; i++) result.Add(points[i]);
            return result;
        }
        var keep = new bool[n];
        keep[0] = true;
        keep[n - 1] = true;
        var spans = new Stack<(int From, int To)>();
        spans.Push((0, n - 1));
        while (spans.Count > 0)
        {
            var (from, to) = spans.Pop();
            if (to - from < 2) continue;
            StrokePoint a = points[from], b = points[to];
            double worst = 1;
            int at = -1;
            for (int i = from + 1; i < to; i++)
            {
                double t = Along(points[i], a, b);
                double off = Distance(points[i], a, b, t) / epsilon;
                double pressure = pressureTolerance > 0 ? Math.Abs(points[i].P - (a.P + ((b.P - a.P) * t))) / pressureTolerance : 0;
                double score = Math.Max(off, pressure);
                if (score > worst)
                {
                    worst = score;
                    at = i;
                }
            }
            if (at < 0) continue;
            keep[at] = true;
            spans.Push((from, at));
            spans.Push((at, to));
        }
        for (int i = 0; i < n; i++)
            if (keep[i]) result.Add(points[i]);
        return result;
    }

    /// Where p falls along a→b, 0–1.
    private static double Along(StrokePoint p, StrokePoint a, StrokePoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double length2 = (dx * dx) + (dy * dy);
        if (length2 <= 0) return 0;
        return Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length2, 0, 1);
    }

    /// The distance from p to the segment a→b at `t`.
    private static double Distance(StrokePoint p, StrokePoint a, StrokePoint b, double t)
    {
        double x = a.X + ((b.X - a.X) * t), y = a.Y + ((b.Y - a.Y) * t);
        double dx = p.X - x, dy = p.Y - y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}

/// A review stamp or sticker: a built-in kind from the stamp pack, or a custom image in the assets.
internal sealed class BoardStamp : IBoardEntity
{
    public string Id { get; set; } = "";

    /// The pack's stamp name ("approve", "question", …); null for a custom one.
    public string? StampKind { get; set; }

    public string? CustomAssetHash { get; set; }

    public string? CustomAssetExtension { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double W { get; set; }

    public double H { get; set; }

    public double Rotation { get; set; }

    public string? AttachedToItemId { get; set; }

    public long CreatedAt { get; set; }
}

/// A comment pinned to a place on the board or to a card.
internal sealed class BoardPinComment : IBoardEntity
{
    public string Id { get; set; } = "";

    public string? TargetItemId { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public string Author { get; set; } = "";

    public string Text { get; set; } = "";

    public long CreatedAt { get; set; }

    public bool Resolved { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<LinkStyle>))]
internal enum LinkStyle
{
    SolidConnector,
    DashedAiSource,
}

/// A line from one card to another.
internal sealed class BoardLink : IBoardEntity
{
    public string Id { get; set; } = "";

    public string FromId { get; set; } = "";

    public string ToId { get; set; } = "";

    public LinkStyle Style { get; set; }

    public long CreatedAt { get; set; }
}
