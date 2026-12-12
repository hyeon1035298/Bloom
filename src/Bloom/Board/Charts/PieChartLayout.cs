using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// PieChart(labels, values, variant?): the values above 0 as slices of one whole, in the order written; the slices after
/// the fifth are folded into one.
internal static class PieChartLayout
{
    /// The label of the folded slice; the renderer shows its own word for a slice with IsOther.
    public const string OtherLabel = "other";

    private const double DonutHole = 0.6;

    private readonly record struct Part(string Label, double Value, bool IsOther, int FoldedCount);

    public static PieChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width)
    {
        width = ChartGeometry.SafeWidth(width);
        string variant = ChartInput.Is(args, "variant", "donut") ? "donut" : "pie";
        var rawLabels = ChartInput.Items(ChartInput.Get(args, "labels"));
        var rawValues = ChartInput.Items(ChartInput.Get(args, "values"));
        int pairs = Math.Min(rawLabels.Count, rawValues.Count);
        var positive = new List<(string Label, double Value)>();
        for (int i = 0; i < pairs; i++)
            if (ChartInput.IsNumber(rawValues[i]) && rawValues[i].Number > 0) positive.Add((ChartInput.Text(rawLabels[i]), ChartGeometry.Clean(rawValues[i].Number)));

        int keep = ChartLimits.PieSlices - 1;
        var parts = new List<Part>();
        for (int i = 0; i < Math.Min(keep, positive.Count); i++) parts.Add(new Part(positive[i].Label, positive[i].Value, false, 1));
        if (positive.Count > keep)
        {
            double otherSum = 0;
            for (int i = keep; i < positive.Count; i++) otherSum += positive[i].Value;
            parts.Add(new Part(OtherLabel, ChartGeometry.Clean(otherSum), true, positive.Count - keep));
        }

        double total = 0;
        foreach (var part in parts) total += part.Value;
        total = ChartGeometry.Clean(total);

        var frame = ChartCircleFrame.Of(width, parts.Count);
        double innerRadius = variant == "donut" ? ChartGeometry.Clean(frame.OuterRadius * 6 / 10) : 0;
        double sliceGap = parts.Count > 1 ? ChartGeometry.MarkGap : 0;
        double angle = 0;
        var slices = new List<PieSlice>();
        var rows = new List<PieRow>();
        for (int i = 0; i < parts.Count; i++)
        {
            var item = parts[i];
            double share = item.Value / total;
            double startAngle = ChartGeometry.Clean(angle);
            double sweepAngle = ChartGeometry.Clean(i == parts.Count - 1 ? 360 - startAngle : share * 360);
            double endAngle = ChartGeometry.Clean(startAngle + sweepAngle);
            angle = endAngle;

            var o0 = ChartGeometry.Polar(frame.Cx, frame.Cy, frame.OuterRadius, startAngle);
            var o1 = ChartGeometry.Polar(frame.Cx, frame.Cy, frame.OuterRadius, endAngle);
            var i0 = innerRadius > 0 ? ChartGeometry.Polar(frame.Cx, frame.Cy, innerRadius, startAngle) : new ChartPoint(frame.Cx, frame.Cy);
            var i1 = innerRadius > 0 ? ChartGeometry.Polar(frame.Cx, frame.Cy, innerRadius, endAngle) : new ChartPoint(frame.Cx, frame.Cy);
            string valueText = ChartNumbers.Value(item.Value), percentText = ChartNumbers.Percent(item.Value, total);
            int colorIndex = i % ChartGeometry.ColorRing;

            slices.Add(new PieSlice(
                i, item.Label, item.IsOther, item.FoldedCount, item.Value, valueText, ChartGeometry.PercentOf(share), percentText, colorIndex,
                startAngle, sweepAngle, endAngle, sweepAngle > 180, o0.X, o0.Y, o1.X, o1.Y, i0.X, i0.Y, i1.X, i1.Y));
            rows.Add(new PieRow(i, item.Label, item.IsOther, valueText, percentText, colorIndex, frame.RowsX, ChartGeometry.Clean(frame.RowsTop + i * frame.RowPitch), frame.RowsWidth, frame.RowHeight));
        }
        return new PieChartPlan(
            width, frame.Height, variant, frame.Diameter, frame.Cx, frame.Cy, frame.OuterRadius, innerRadius, sliceGap, total, frame.LegendPosition, slices, rows);
    }
}
