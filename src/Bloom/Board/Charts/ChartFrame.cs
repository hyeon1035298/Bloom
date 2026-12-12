using System;
using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// The pieces of a chart's frame the layouts share: the legend, the axis names and numbers, and the plot rectangle.
internal static class ChartFrame
{
    /// Legend entries: an 8 wide swatch, 5 of space, the name; 12 between entries, rows 14 tall with 3 between.
    private const double SwatchBlock = 13, EntryGap = 12, RowPitch = 17, LegendBottom = 20, SwatchDrop = 3, TextDrop = 11;

    /// Where the tick numbers sit against the axis.
    private const double TickTextGap = 6, YTickBaseline = 3.5, XTickDrop = 13;

    /// The room left of the plot for the tick numbers, at least this much.
    private const double MinTickGutter = 26, GutterPad = 8;

    /// The room below the plot, without and with an x axis name.
    private const double BottomPlain = 18, BottomTitled = 31;

    /// The legend for the series names (shown for two or more), wrapped inside `width`.
    public static ChartLegend Legend(IReadOnlyList<string> names, double width, Func<string, double> measure)
    {
        if (names.Count < 2) return new ChartLegend(false, 0, []);
        double x = 0, y = 0;
        var items = new List<ChartLegendItem>(names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            string label = names[i];
            double itemWidth = SwatchBlock + Math.Ceiling(measure(label));
            if (x > 0 && x + itemWidth > width)
            {
                x = 0;
                y += RowPitch;
            }
            items.Add(new ChartLegendItem(
                i, label, i % ChartGeometry.ColorRing,
                ChartGeometry.Clean(x), ChartGeometry.Clean(y),
                ChartGeometry.Clean(x), ChartGeometry.Clean(y + SwatchDrop),
                ChartGeometry.Clean(x + SwatchBlock), ChartGeometry.Clean(y + TextDrop),
                ChartGeometry.Clean(itemWidth)));
            x += itemWidth + EntryGap;
        }
        return new ChartLegend(true, ChartGeometry.Clean(y + LegendBottom), items);
    }

    /// The y axis name (above the plot, at the left) and the x axis name (below it, at the right end), when given.
    public static List<ChartAxisLabel> AxisLabels(string yTitle, string xTitle, double bodyTop, double totalHeight, double plotRight)
    {
        var labels = new List<ChartAxisLabel>();
        if (yTitle.Length > 0) labels.Add(new ChartAxisLabel("y", yTitle, 0, ChartGeometry.Clean(bodyTop + 10), "start"));
        if (xTitle.Length > 0) labels.Add(new ChartAxisLabel("x", xTitle, ChartGeometry.Clean(plotRight), ChartGeometry.Clean(totalHeight - 2), "end"));
        return labels;
    }

    /// The room left of a plot for the widest tick number.
    public static double LeftGutter(IReadOnlyList<double> ticks, Func<string, double> measure)
    {
        double widest = 0;
        foreach (double tick in ticks) widest = Math.Max(widest, Math.Ceiling(measure(ChartNumbers.Value(tick))));
        return Math.Max(MinTickGutter, widest + GutterPad);
    }

    /// The height of the plot area of a column, line, area or scatter chart: half again of the width, 140 to 240.
    public static double BodyHeight(double width) => ChartGeometry.Clamp(ChartGeometry.Round(width * 0.56), 140, 240);

    /// How many ticks a scale aims for: fewer in a narrow card.
    public static int TargetSteps(double width) => width < 240 ? 3 : 4;

    /// The room below the plot.
    public static double BottomPad(string xTitle) => xTitle.Length > 0 ? BottomTitled : BottomPlain;

    /// The plot of a chart with a y axis on the left: below the legend and `topPad`, `rightPad` short of the right edge.
    public static ChartPlot Plot(double width, ChartLegend legend, double bodyHeight, double leftPad, double topPad, double bottomPad, double rightPad) =>
        new(
            ChartGeometry.Clean(leftPad), ChartGeometry.Clean(legend.Height + topPad),
            ChartGeometry.Clean(Math.Max(1, width - leftPad - rightPad)),
            ChartGeometry.Clean(Math.Max(1, bodyHeight - topPad - bottomPad)));

    /// The ticks of a vertical axis drawn over `plot`.
    public static List<ChartYTick> YTicks(ChartScaleResult scale, ChartPlot plot)
    {
        double span = scale.Max - scale.Min;
        var ticks = new List<ChartYTick>(scale.Ticks.Count);
        foreach (double t in scale.Ticks)
        {
            double y = ChartGeometry.Clean(plot.Y + plot.Height - (t - scale.Min) / span * plot.Height);
            ticks.Add(new ChartYTick(t, ChartNumbers.Value(t), y, ChartGeometry.Clean(plot.X - TickTextGap), ChartGeometry.Clean(y + YTickBaseline), t == 0));
        }
        return ticks;
    }

    /// The ticks of a horizontal axis drawn over `plot`.
    public static List<ChartXTick> XTicks(ChartScaleResult scale, ChartPlot plot)
    {
        double span = scale.Max - scale.Min, textY = ChartGeometry.Clean(plot.Y + plot.Height + XTickDrop);
        var ticks = new List<ChartXTick>(scale.Ticks.Count);
        foreach (double t in scale.Ticks)
        {
            double x = ChartGeometry.Clean(plot.X + (t - scale.Min) / span * plot.Width);
            ticks.Add(new ChartXTick(t, ChartNumbers.Value(t), x, x, textY, t == 0));
        }
        return ticks;
    }

    /// The y of a category label under a plot.
    public static double CategoryLabelY(ChartPlot plot) => ChartGeometry.Clean(plot.Y + plot.Height + XTickDrop);
}
