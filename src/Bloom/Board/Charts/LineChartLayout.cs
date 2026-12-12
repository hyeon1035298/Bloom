using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// LineChart(labels, series, variant?, xLabel?, yLabel?): lines over ordered labels, "linear" or "step".
internal static class LineChartLayout
{
    public static LineChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var labels = ChartInput.Labels(ChartInput.Get(args, "labels"), ChartLimits.ChartLabels);
        var series = ChartInput.Series(ChartInput.Get(args, "series"), ChartLimits.ChartSeries, labels.Count);
        bool step = ChartInput.Is(args, "variant", "step");
        string yTitle = ChartInput.AxisTitle(ChartInput.Get(args, "yLabel")), xTitle = ChartInput.AxisTitle(ChartInput.Get(args, "xLabel"));

        var legend = ChartFrame.Legend(series.ConvertAll(s => s.Category), width, measure);
        double bodyHeight = ChartFrame.BodyHeight(width), height = ChartGeometry.Clean(legend.Height + bodyHeight);
        var every = new List<double>();
        foreach (var s in series)
            for (int i = 0; i < labels.Count; i++)
                if (s.Values[i] is { } v) every.Add(v);
        var yScale = ChartScale.Fit(every, ChartFrame.TargetSteps(width));

        double topPad = yTitle.Length > 0 ? 20 : 8, bottomPad = ChartFrame.BottomPad(xTitle), rightPad = 8;
        double leftPad = ChartFrame.LeftGutter(yScale.Ticks, measure);
        var plot = ChartFrame.Plot(width, legend, bodyHeight, leftPad, topPad, bottomPad, rightPad);
        double ySpan = yScale.Max - yScale.Min;
        int count = labels.Count;
        double YOf(double v) => ChartGeometry.Clean(plot.Y + plot.Height - (v - yScale.Min) / ySpan * plot.Height);
        double XOf(int i) => ChartGeometry.Clean(count <= 1 ? plot.X + plot.Width / 2 : plot.X + plot.Width * i / (count - 1));
        var yTicks = ChartFrame.YTicks(yScale, plot);
        var axisLabels = ChartFrame.AxisLabels(yTitle, xTitle, legend.Height, height, plot.X + plot.Width);
        double labelY = ChartFrame.CategoryLabelY(plot);
        var xLabels = new List<ChartCategoryLabel>(count);
        for (int i = 0; i < count; i++) xLabels.Add(new ChartCategoryLabel(i, labels[i], XOf(i), labelY, "middle"));

        var outSeries = new List<LineSeriesPlan>(series.Count);
        for (int k = 0; k < series.Count; k++)
        {
            var points = new List<LinePoint>();
            var segments = new List<IReadOnlyList<ChartPoint>>();
            var run = new List<ChartPoint>();
            for (int i = 0; i < count; i++)
            {
                if (series[k].Values[i] is not { } v)
                {
                    if (run.Count > 0)
                    {
                        segments.Add(ChartPolyline.Expand(run, step));
                        run = [];
                    }
                    continue;
                }
                var point = new LinePoint(i, labels[i], v, ChartNumbers.Value(v), XOf(i), YOf(v));
                points.Add(point);
                run.Add(new ChartPoint(point.X, point.Y));
            }
            if (run.Count > 0) segments.Add(ChartPolyline.Expand(run, step));
            outSeries.Add(new LineSeriesPlan(k, series[k].Category, k % ChartGeometry.ColorRing, points, segments));
        }
        return new LineChartPlan(width, height, step ? "step" : "linear", 4, 2, 2, legend, plot, yScale, yTicks, xLabels, axisLabels, outSeries);
    }
}
