using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// HorizontalBarChart(labels, series, variant?, xLabel?, yLabel?): one row per category, sized from the row count.
internal static class HorizontalBarChartLayout
{
    private const int ValueLabelMaxCategories = 8;
    private const double GroupedBar = 10, SingleBar = 14, GroupedRowPad = 10, SingleRow = 24, MinRows = 24, LabelPad = 8, MinLeftPad = 26, MinRightPad = 30;
    private const double LabelGap = 6, LabelBaseline = 3.5;

    public static HorizontalBarChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var labels = ChartInput.Labels(ChartInput.Get(args, "labels"), ChartLimits.ChartLabels);
        var series = ChartInput.Series(ChartInput.Get(args, "series"), ChartLimits.ChartSeries, labels.Count);
        bool stacked = ChartInput.Is(args, "variant", "stacked");
        string variant = stacked ? "stacked" : "grouped";
        string yTitle = ChartInput.AxisTitle(ChartInput.Get(args, "yLabel")), xTitle = ChartInput.AxisTitle(ChartInput.Get(args, "xLabel"));

        var legend = ChartFrame.Legend(series.ConvertAll(s => s.Category), width, measure);
        int count = labels.Count, sCount = series.Count;
        bool showValueLabels = sCount == 1 && count > 0 && count <= ValueLabelMaxCategories;
        bool grouped = !stacked && sCount > 1;
        double barH = grouped ? GroupedBar : SingleBar;
        double rowHeight = grouped ? sCount * barH + (sCount - 1) * ChartGeometry.MarkGap + GroupedRowPad : SingleRow;
        double topPad = yTitle.Length > 0 ? 18 : 0, bottomPad = ChartFrame.BottomPad(xTitle);
        double rowsBlockHeight = Math.Max(MinRows, count * rowHeight);
        double height = ChartGeometry.Clean(legend.Height + topPad + rowsBlockHeight + bottomPad);

        var xScale = ChartScale.FromZero(BarMarks.ScaleInputs(series, count, stacked), ChartFrame.TargetSteps(width));
        double widestLabel = 0;
        foreach (string label in labels) widestLabel = Math.Max(widestLabel, Math.Ceiling(measure(label)));
        double leftPad = Math.Max(MinLeftPad, Math.Min(Math.Floor(width * 0.5), widestLabel + LabelPad));
        double rightPad = 10;
        if (showValueLabels)
        {
            double widestValue = 0;
            for (int i = 0; i < count; i++)
                if (series[0].Values[i] is { } v) widestValue = Math.Max(widestValue, Math.Ceiling(measure(ChartNumbers.Value(v))));
            rightPad = Math.Max(MinRightPad, widestValue + 10);
        }

        var plot = new ChartPlot(
            ChartGeometry.Clean(leftPad), ChartGeometry.Clean(legend.Height + topPad),
            ChartGeometry.Clean(Math.Max(1, width - leftPad - rightPad)), ChartGeometry.Clean(rowsBlockHeight));
        double xSpan = xScale.Max - xScale.Min;
        double XOf(double v) => ChartGeometry.Clean(plot.X + (v - xScale.Min) / xSpan * plot.Width);
        double zeroX = XOf(0);
        var xTicks = ChartFrame.XTicks(xScale, plot);
        var axisLabels = ChartFrame.AxisLabels(yTitle, xTitle, legend.Height, height, plot.X + plot.Width);

        var yLabels = new List<ChartCategoryLabel>();
        var marks = new BarMarks(true, showValueLabels);
        for (int i = 0; i < count; i++)
        {
            double rowTop = plot.Y + i * rowHeight;
            yLabels.Add(new ChartCategoryLabel(i, labels[i], ChartGeometry.Clean(plot.X - LabelGap), ChartGeometry.Clean(rowTop + rowHeight / 2 + LabelBaseline), "end"));
            if (sCount > 0 && !stacked)
            {
                double groupH = sCount * barH + (sCount - 1) * ChartGeometry.MarkGap, y0 = rowTop + (rowHeight - groupH) / 2;
                for (int k = 0; k < sCount; k++)
                {
                    if (series[k].Values[i] is not { } v) continue;
                    double vx = XOf(v), by = ChartGeometry.Clean(y0 + k * (barH + ChartGeometry.MarkGap));
                    marks.Push(k, i, series[k].Category, labels[i], v, ChartGeometry.Clean(Math.Min(zeroX, vx)), by, ChartGeometry.Clean(Math.Abs(vx - zeroX)), barH, v >= 0 ? ChartEnds.Right : ChartEnds.Left);
                }
            }
            else if (sCount > 0)
            {
                marks.AppendStacked(series, labels, i, ChartGeometry.Clean(rowTop + (rowHeight - barH) / 2), barH, XOf, zeroX);
            }
        }
        return new HorizontalBarChartPlan(width, height, variant, ChartGeometry.MarkGap, zeroX, showValueLabels, legend, plot, xScale, xTicks, yLabels, axisLabels, marks.Bars, marks.ValueLabels);
    }
}
