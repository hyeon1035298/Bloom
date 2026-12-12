using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// ScatterChart(datasets, xLabel?, yLabel?): dots on two number axes. The first 200 dots with a number x and y are kept.
internal static class ScatterChartLayout
{
    private readonly record struct Dot(double X, double Y, bool HasZ, double Z);

    public static ScatterChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var rawSets = ChartInput.Items(ChartInput.Get(args, "datasets"));
        int setCount = Math.Min(ChartLimits.ChartSeries, rawSets.Count);
        string yTitle = ChartInput.AxisTitle(ChartInput.Get(args, "yLabel")), xTitle = ChartInput.AxisTitle(ChartInput.Get(args, "xLabel"));

        var sets = new List<(string Name, List<Dot> Dots)>();
        var allX = new List<double>();
        var allY = new List<double>();
        int totalPoints = 0;
        for (int k = 0; k < setCount; k++)
        {
            var props = ChartInput.Props(rawSets[k]);
            var rawPoints = ChartInput.Items(ChartInput.Get(props, "points"));
            var dots = new List<Dot>();
            for (int i = 0; i < rawPoints.Count && totalPoints < ChartLimits.ScatterPoints; i++)
            {
                var point = ChartInput.Props(rawPoints[i]);
                if (ChartInput.Number(ChartInput.Get(point, "x")) is not { } x || ChartInput.Number(ChartInput.Get(point, "y")) is not { } y) continue;
                double? z = ChartInput.Number(ChartInput.Get(point, "z"));
                allX.Add(x);
                allY.Add(y);
                dots.Add(new Dot(x, y, z is not null, z ?? 0));
                totalPoints++;
            }
            sets.Add((ChartInput.Text(ChartInput.Get(props, "name")), dots));
        }

        var legend = ChartFrame.Legend(sets.ConvertAll(s => s.Name), width, measure);
        double bodyHeight = ChartFrame.BodyHeight(width), height = ChartGeometry.Clean(legend.Height + bodyHeight);
        int steps = ChartFrame.TargetSteps(width);
        var xScale = ChartScale.Fit(allX, steps);
        var yScale = ChartScale.Fit(allY, steps);
        double topPad = yTitle.Length > 0 ? 20 : 8, bottomPad = ChartFrame.BottomPad(xTitle), rightPad = 8;
        double leftPad = ChartFrame.LeftGutter(yScale.Ticks, measure);
        var plot = ChartFrame.Plot(width, legend, bodyHeight, leftPad, topPad, bottomPad, rightPad);
        double xSpan = xScale.Max - xScale.Min, ySpan = yScale.Max - yScale.Min;
        double Px(double v) => ChartGeometry.Clean(plot.X + (v - xScale.Min) / xSpan * plot.Width);
        double Py(double v) => ChartGeometry.Clean(plot.Y + plot.Height - (v - yScale.Min) / ySpan * plot.Height);

        var datasets = new List<ScatterSetPlan>(sets.Count);
        for (int k = 0; k < sets.Count; k++)
        {
            var points = new List<ScatterPointPlan>(sets[k].Dots.Count);
            for (int i = 0; i < sets[k].Dots.Count; i++)
            {
                var dot = sets[k].Dots[i];
                points.Add(new ScatterPointPlan(
                    i, dot.X, dot.Y, ChartNumbers.Value(dot.X), ChartNumbers.Value(dot.Y), dot.HasZ, dot.Z, dot.HasZ ? ChartNumbers.Value(dot.Z) : "", Px(dot.X), Py(dot.Y)));
            }
            datasets.Add(new ScatterSetPlan(k, sets[k].Name, k % ChartGeometry.ColorRing, points));
        }
        return new ScatterChartPlan(
            width, height, 3, 1, totalPoints, legend, plot, xScale, yScale, ChartFrame.XTicks(xScale, plot), ChartFrame.YTicks(yScale, plot),
            ChartFrame.AxisLabels(yTitle, xTitle, legend.Height, height, plot.X + plot.Width), datasets);
    }
}
