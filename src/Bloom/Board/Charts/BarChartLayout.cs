using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// BarChart(labels, series, variant?, xLabel?, yLabel?): vertical bars, grouped or stacked, on an axis that starts at 0.
internal static class BarChartLayout
{
    private const double MaxBarWidth = 18, BandShare = 0.72;
    private const int ValueLabelMaxCategories = 8;

    /// The plan for the props `args` at `width`; `measure` gives the width of a text.
    public static BarChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var labels = ChartInput.Labels(ChartInput.Get(args, "labels"), ChartLimits.ChartLabels);
        var series = ChartInput.Series(ChartInput.Get(args, "series"), ChartLimits.ChartSeries, labels.Count);
        bool stacked = ChartInput.Is(args, "variant", "stacked");
        string variant = stacked ? "stacked" : "grouped";
        string yTitle = ChartInput.AxisTitle(ChartInput.Get(args, "yLabel")), xTitle = ChartInput.AxisTitle(ChartInput.Get(args, "xLabel"));

        var legend = ChartFrame.Legend(series.ConvertAll(s => s.Category), width, measure);
        double bodyHeight = ChartFrame.BodyHeight(width), height = ChartGeometry.Clean(legend.Height + bodyHeight);
        bool showValueLabels = series.Count == 1 && labels.Count > 0 && labels.Count <= ValueLabelMaxCategories;
        var yScale = ChartScale.FromZero(BarMarks.ScaleInputs(series, labels.Count, stacked), ChartFrame.TargetSteps(width));

        double topPad = yTitle.Length > 0 ? 24 : 14, bottomPad = ChartFrame.BottomPad(xTitle), leftPad = ChartFrame.LeftGutter(yScale.Ticks, measure);
        var plot = ChartFrame.Plot(width, legend, bodyHeight, leftPad, topPad, bottomPad, 0);
        double ySpan = yScale.Max - yScale.Min;
        double YOf(double v) => ChartGeometry.Clean(plot.Y + plot.Height - (v - yScale.Min) / ySpan * plot.Height);
        double zeroY = YOf(0);
        var yTicks = ChartFrame.YTicks(yScale, plot);
        var axisLabels = ChartFrame.AxisLabels(yTitle, xTitle, legend.Height, height, plot.X + plot.Width);

        var xLabels = new List<ChartCategoryLabel>();
        var marks = new BarMarks(false, showValueLabels);
        int count = labels.Count, sCount = series.Count;
        if (count > 0)
        {
            double band = plot.Width / count, labelY = ChartFrame.CategoryLabelY(plot);
            for (int i = 0; i < count; i++) xLabels.Add(new ChartCategoryLabel(i, labels[i], ChartGeometry.Clean(plot.X + band * i + band / 2), labelY, "middle"));
            if (sCount > 0 && !stacked)
            {
                double usable = band * BandShare;
                double gap = sCount > 1 && usable - (sCount - 1) * ChartGeometry.MarkGap >= sCount ? ChartGeometry.MarkGap : 0;
                double bw = ChartGeometry.Clean(Math.Min(MaxBarWidth, Math.Max(1, (usable - (sCount - 1) * gap) / sCount)));
                double groupWidth = sCount * bw + (sCount - 1) * gap;
                for (int i = 0; i < count; i++)
                {
                    double x0 = plot.X + band * i + (band - groupWidth) / 2;
                    for (int k = 0; k < sCount; k++)
                    {
                        if (series[k].Values[i] is not { } v) continue;
                        double vy = YOf(v), bx = ChartGeometry.Clean(x0 + k * (bw + gap));
                        marks.Push(k, i, series[k].Category, labels[i], v, bx, ChartGeometry.Clean(Math.Min(zeroY, vy)), bw, ChartGeometry.Clean(Math.Abs(zeroY - vy)), v >= 0 ? ChartEnds.Top : ChartEnds.Bottom);
                    }
                }
            }
            else if (sCount > 0)
            {
                double bw = ChartGeometry.Clean(Math.Min(MaxBarWidth, Math.Max(1, band * BandShare)));
                for (int i = 0; i < count; i++)
                    marks.AppendStacked(series, labels, i, ChartGeometry.Clean(plot.X + band * i + (band - bw) / 2), bw, YOf, zeroY);
            }
        }
        return new BarChartPlan(width, height, variant, ChartGeometry.MarkGap, zeroY, showValueLabels, legend, plot, yScale, yTicks, xLabels, axisLabels, marks.Bars, marks.ValueLabels);
    }
}
