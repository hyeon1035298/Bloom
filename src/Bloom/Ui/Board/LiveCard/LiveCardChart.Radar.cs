using System.Linq;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Charts;

namespace Bloom.Ui.Board;

/// The radar chart: a web of rings and axes on one scale, a filled outline per series, a dot at each value.
internal sealed partial class LiveCardChart
{
    private void DrawRadar(DrawingContext dc, RadarChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        if (p.Empty) return;
        var centre = new Point(p.Cx, p.Cy);
        foreach (var axis in p.Axes) dc.DrawLine(ink.Grid, centre, new Point(axis.X, axis.Y));
        foreach (var ring in p.Rings)
        {
            dc.DrawGeometry(null, ring.IsOuter ? ink.Axis : ink.Grid, Polyline(ring.Points, closed: true));
            LiveCardChartText.Draw(dc, ring.Text, LiveCardChartText.Small, ink.Dim, ring.LabelX, ring.LabelY, "end", ink.PixelsPerDip);
        }
        foreach (var axis in p.Axes) LiveCardChartText.Draw(dc, axis.Label, LiveCardChartText.Small, ink.Dim, axis.LabelX, axis.LabelY, axis.Anchor, ink.PixelsPerDip);
        foreach (var series in p.Series)
        {
            var brush = ink.Of(series.ColorIndex);
            var fill = brush.Clone();
            fill.Opacity = p.FillOpacity;
            fill.Freeze();
            var outline = Polyline(series.Vertices.Select(v => new ChartPoint(v.X, v.Y)).ToList(), closed: true);
            dc.DrawGeometry(fill, LinePen(brush, p.StrokeWidth), outline);
            foreach (var vertex in series.Vertices)
            {
                var at = new Point(vertex.X, vertex.Y);
                dc.DrawEllipse(brush, null, at, p.DotRadius, p.DotRadius);
                if (vertex.HasValue)
                    TipDot(at, p.DotRadius, p.Axes[vertex.Index].RawLabel, series.Category.Length > 0 ? series.Category + "  " + vertex.ValueText : vertex.ValueText);
            }
        }
    }
}
