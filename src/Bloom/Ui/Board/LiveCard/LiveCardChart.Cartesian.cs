using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Charts;

namespace Bloom.Ui.Board;

/// The charts on a plot with axes: bars, lines, areas and scatter.
internal sealed partial class LiveCardChart
{
    private void DrawBar(DrawingContext dc, BarChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        DrawAxisLabels(dc, p.AxisLabels, ink);
        DrawYTicks(dc, p.Plot, p.YTicks, ink);
        DrawCategoryLabels(dc, p.XLabels, ink);
        DrawBars(dc, p.Bars, p.ValueLabels, ink);
    }

    private void DrawHorizontalBar(DrawingContext dc, HorizontalBarChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        DrawAxisLabels(dc, p.AxisLabels, ink);
        DrawXTicks(dc, p.Plot, p.XTicks, ink);
        DrawCategoryLabels(dc, p.YLabels, ink);
        DrawBars(dc, p.Bars, p.ValueLabels, ink);
    }

    private void DrawBars(DrawingContext dc, IReadOnlyList<BarMark> bars, IReadOnlyList<BarValueLabel> valueLabels, LiveCardChartInk ink)
    {
        foreach (var bar in bars)
        {
            if (bar.Width <= 0 || bar.Height <= 0) continue;
            var shape = Rounded(bar.X, bar.Y, bar.Width, bar.Height, bar.Radii);
            dc.DrawGeometry(ink.Of(bar.ColorIndex), null, shape);
            var reach = new RectangleGeometry(new Rect(bar.X - HitReach, bar.Y - HitReach, bar.Width + (2 * HitReach), bar.Height + (2 * HitReach)));
            Tip(reach, bar.Label, bar.Series.Length > 0 ? bar.Series + "  " + bar.ValueText : bar.ValueText);
        }
        foreach (var label in valueLabels) LiveCardChartText.Draw(dc, label.Text, LiveCardChartText.Small, ink.Text, label.X, label.Y, label.Anchor, ink.PixelsPerDip);
    }

    private void DrawLine(DrawingContext dc, LineChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        DrawAxisLabels(dc, p.AxisLabels, ink);
        DrawYTicks(dc, p.Plot, p.YTicks, ink);
        DrawCategoryLabels(dc, p.XLabels, ink);
        var ring = new Pen(ink.Ground, p.DotRingWidth);
        foreach (var series in p.Series)
        {
            var brush = ink.Of(series.ColorIndex);
            var pen = LinePen(brush, p.StrokeWidth);
            foreach (var segment in series.Segments)
                if (segment.Count > 1) dc.DrawGeometry(null, pen, Polyline(segment));
            foreach (var point in series.Points)
            {
                var centre = new Point(point.X, point.Y);
                dc.DrawEllipse(brush, ring, centre, p.DotRadius, p.DotRadius);
                TipDot(centre, p.DotRadius, point.Label, series.Category.Length > 0 ? series.Category + "  " + point.ValueText : point.ValueText);
            }
        }
    }

    private void DrawArea(DrawingContext dc, AreaChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        DrawAxisLabels(dc, p.AxisLabels, ink);
        DrawYTicks(dc, p.Plot, p.YTicks, ink);
        DrawCategoryLabels(dc, p.XLabels, ink);
        foreach (var series in p.Series)
        {
            var brush = ink.Of(series.ColorIndex);
            var fill = brush.Clone();
            fill.Opacity = p.FillOpacity;
            fill.Freeze();
            var pen = LinePen(brush, p.StrokeWidth);
            foreach (var band in series.Bands)
            {
                dc.DrawGeometry(fill, null, Polyline(band.Polygon, closed: true));
                if (band.TopPoints.Count > 1) dc.DrawGeometry(null, pen, Polyline(band.TopPoints));
            }
        }
        AddAreaTips(p);
    }

    /// One tooltip area per label: the column of the plot round it, listing every series' value there.
    private void AddAreaTips(AreaChartPlan p)
    {
        var columns = new SortedDictionary<int, (double X, string Label, List<string> Values)>();
        foreach (var series in p.Series)
        {
            foreach (var point in series.Points)
            {
                if (!columns.TryGetValue(point.Index, out var column)) columns[point.Index] = column = (point.X, point.Label, []);
                column.Values.Add(series.Category.Length > 0 ? series.Category + "  " + point.ValueText : point.ValueText);
            }
        }
        var xs = columns.Values.Select(c => c.X).ToList();
        for (int i = 0; i < xs.Count; i++)
        {
            double left = i == 0 ? p.Plot.X : (xs[i - 1] + xs[i]) / 2;
            double right = i == xs.Count - 1 ? p.Plot.X + p.Plot.Width : (xs[i] + xs[i + 1]) / 2;
            var column = columns.Values.ElementAt(i);
            Tip(new RectangleGeometry(new Rect(left, p.Plot.Y, Math.Max(1, right - left), p.Plot.Height)), [column.Label, .. column.Values]);
        }
    }

    private void DrawScatter(DrawingContext dc, ScatterChartPlan p, LiveCardChartInk ink)
    {
        DrawLegend(dc, p.Legend, ink);
        DrawAxisLabels(dc, p.AxisLabels, ink);
        DrawYTicks(dc, p.Plot, p.YTicks, ink);
        DrawXTicks(dc, p.Plot, p.XTicks, ink);
        var ring = new Pen(ink.Ground, p.DotRingWidth);
        foreach (var set in p.Datasets)
        {
            var brush = ink.Of(set.ColorIndex);
            foreach (var point in set.Points)
            {
                var centre = new Point(point.X, point.Y);
                dc.DrawEllipse(brush, ring, centre, p.DotRadius, p.DotRadius);
                TipDot(centre, p.DotRadius, set.Name, "x " + point.XText + "  y " + point.YText, point.HasZ ? "z " + point.ZText : "");
            }
        }
    }
}
