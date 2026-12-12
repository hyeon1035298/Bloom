using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// AreaChart(labels, series, variant?, xLabel?, yLabel?): filled areas, stacked from two series on. Values below 0 and
/// missing values in a stack count as 0; one series breaks at a missing value.
internal static class AreaChartLayout
{
    /// A card narrower than this writes only three x labels.
    private const double NarrowWidth = 240;
    private const int NarrowLabelLimit = 3;

    private readonly record struct Edge(double X, double LowerY, double UpperY);

    public static AreaChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var labels = ChartInput.Labels(ChartInput.Get(args, "labels"), ChartLimits.ChartLabels);
        var series = ChartInput.Series(ChartInput.Get(args, "series"), ChartLimits.ChartSeries, labels.Count);
        bool step = ChartInput.Is(args, "variant", "step");
        string yTitle = ChartInput.AxisTitle(ChartInput.Get(args, "yLabel")), xTitle = ChartInput.AxisTitle(ChartInput.Get(args, "xLabel"));

        int count = labels.Count, sCount = series.Count;
        bool stacked = sCount >= 2;
        var legend = ChartFrame.Legend(series.ConvertAll(s => s.Category), width, measure);
        double bodyHeight = ChartFrame.BodyHeight(width), height = ChartGeometry.Clean(legend.Height + bodyHeight);

        var scaleInputs = new List<double>();
        if (stacked)
        {
            for (int i = 0; i < count; i++)
            {
                double sum = 0;
                for (int k = 0; k < sCount; k++)
                    if (series[k].Values[i] is { } v && v > 0) sum += v;
                scaleInputs.Add(sum);
            }
        }
        else if (sCount == 1)
        {
            for (int i = 0; i < count; i++)
                if (series[0].Values[i] is { } v) scaleInputs.Add(v > 0 ? v : 0);
        }

        var yScale = ChartScale.FromZero(scaleInputs, ChartFrame.TargetSteps(width));
        double topPad = yTitle.Length > 0 ? 20 : 8, bottomPad = ChartFrame.BottomPad(xTitle), rightPad = 8;
        double leftPad = ChartFrame.LeftGutter(yScale.Ticks, measure);
        var plot = ChartFrame.Plot(width, legend, bodyHeight, leftPad, topPad, bottomPad, rightPad);
        double ySpan = yScale.Max - yScale.Min;
        double YOf(double v) => ChartGeometry.Clean(plot.Y + plot.Height - (v - yScale.Min) / ySpan * plot.Height);
        double XOf(int i) => ChartGeometry.Clean(count <= 1 ? plot.X + plot.Width / 2 : plot.X + plot.Width * i / (count - 1));
        var yTicks = ChartFrame.YTicks(yScale, plot);
        var axisLabels = ChartFrame.AxisLabels(yTitle, xTitle, legend.Height, height, plot.X + plot.Width);

        bool thinned = width < NarrowWidth && count > NarrowLabelLimit;
        double labelY = ChartFrame.CategoryLabelY(plot);
        var indices = new List<int>();
        if (thinned) indices.AddRange([0, (count - 1) / 2, count - 1]);
        else for (int i = 0; i < count; i++) indices.Add(i);
        var xLabels = indices.ConvertAll(idx => new ChartCategoryLabel(idx, labels[idx], XOf(idx), labelY, "middle"));

        var outSeries = new List<AreaSeriesPlan>();
        if (stacked)
        {
            var baseline = new double[count];
            for (int k = 0; k < sCount; k++)
            {
                var points = new List<AreaPoint>();
                var run = new List<Edge>();
                for (int i = 0; i < count; i++)
                {
                    double clamped = series[k].Values[i] is { } raw && raw > 0 ? ChartGeometry.Clean(raw) : 0;
                    double lower = baseline[i], upper = ChartGeometry.Clean(lower + clamped);
                    baseline[i] = upper;
                    double x = XOf(i), lowerY = YOf(lower), upperY = YOf(upper);
                    points.Add(new AreaPoint(i, labels[i], clamped, ChartNumbers.Value(clamped), lower, upper, x, upperY));
                    run.Add(new Edge(x, lowerY, upperY));
                }
                outSeries.Add(new AreaSeriesPlan(k, series[k].Category, k % ChartGeometry.ColorRing, points, run.Count > 0 ? [Band(run, step)] : []));
            }
        }
        else if (sCount == 1)
        {
            var points = new List<AreaPoint>();
            var bands = new List<AreaBand>();
            var run = new List<Edge>();
            double zeroY = YOf(0);
            for (int i = 0; i < count; i++)
            {
                if (series[0].Values[i] is not { } raw)
                {
                    if (run.Count > 0)
                    {
                        bands.Add(Band(run, step));
                        run = [];
                    }
                    continue;
                }
                double clamped = raw > 0 ? ChartGeometry.Clean(raw) : 0, x = XOf(i), upperY = YOf(clamped);
                points.Add(new AreaPoint(i, labels[i], clamped, ChartNumbers.Value(clamped), 0, clamped, x, upperY));
                run.Add(new Edge(x, zeroY, upperY));
            }
            if (run.Count > 0) bands.Add(Band(run, step));
            outSeries.Add(new AreaSeriesPlan(0, series[0].Category, 0, points, bands));
        }
        return new AreaChartPlan(width, height, step ? "step" : "linear", stacked, thinned, 0.3, 2, legend, plot, yScale, yTicks, xLabels, axisLabels, outSeries);
    }

    private static AreaBand Band(List<Edge> run, bool step)
    {
        var top = ChartPolyline.Expand(run.ConvertAll(p => new ChartPoint(p.X, p.UpperY)), step);
        var bottom = ChartPolyline.Expand(run.ConvertAll(p => new ChartPoint(p.X, p.LowerY)), step);
        var polygon = new List<ChartPoint>(top);
        for (int i = bottom.Count - 1; i >= 0; i--) polygon.Add(bottom[i]);
        return new AreaBand(top, bottom, polygon);
    }
}
