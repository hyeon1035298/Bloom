using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// RadialChart(labels, values): one ring per label, each as long as its value against the largest, up to 270 degrees
/// clockwise from 12 o'clock. A value of 0 or less, or a missing one, keeps its track without an arc.
internal static class RadialChartLayout
{
    private const double MaxSweep = 270, InnerShare = 0.3;

    public static RadialChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width)
    {
        width = ChartGeometry.SafeWidth(width);
        var rawLabels = ChartInput.Items(ChartInput.Get(args, "labels"));
        var rawValues = ChartInput.Items(ChartInput.Get(args, "values"));
        int count = Math.Min(ChartLimits.RadialBars, Math.Min(rawLabels.Count, rawValues.Count));

        double maxValue = 0;
        var items = new List<(string Label, bool HasValue, double Value)>();
        for (int i = 0; i < count; i++)
        {
            bool hasValue = ChartInput.IsNumber(rawValues[i]);
            double v = hasValue ? ChartGeometry.Clean(rawValues[i].Number) : 0;
            if (hasValue && v > maxValue) maxValue = v;
            items.Add((ChartInput.Text(rawLabels[i]), hasValue, v));
        }

        var frame = ChartCircleFrame.Of(width, count);
        double outerRadius = frame.OuterRadius, innerRadius = ChartGeometry.Clean(outerRadius * 3 / 10);
        var rings = new List<RadialRing>();
        var rows = new List<RadialRow>();
        if (count > 0)
        {
            double span = outerRadius - innerRadius;
            double gap = span - (count - 1) * ChartGeometry.MarkGap >= count ? ChartGeometry.MarkGap : 0;
            double thickness = ChartGeometry.Clean(Math.Max(1, (span - (count - 1) * gap) / count)), pitch = thickness + gap;
            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                double ringOuter = ChartGeometry.Clean(outerRadius - i * pitch);
                double ringInner = ChartGeometry.Clean(ringOuter - thickness), center = ChartGeometry.Clean(ringOuter - thickness / 2);
                bool hasArc = item.HasValue && item.Value > 0 && maxValue > 0;
                double sweep = hasArc ? ChartGeometry.Clean(item.Value / maxValue * MaxSweep) : 0;
                var p0 = ChartGeometry.Polar(frame.Cx, frame.Cy, center, 0);
                var p1 = ChartGeometry.Polar(frame.Cx, frame.Cy, center, sweep);
                var pTrack = ChartGeometry.Polar(frame.Cx, frame.Cy, center, MaxSweep);
                string valueText = item.HasValue ? ChartNumbers.Value(item.Value) : "";
                int colorIndex = i % ChartGeometry.ColorRing;

                rings.Add(new RadialRing(
                    i, item.Label, item.HasValue, item.Value, valueText, colorIndex, ringOuter, ringInner, center, thickness, hasArc, 0, sweep, sweep, MaxSweep,
                    sweep > 180, p0.X, p0.Y, p1.X, p1.Y, pTrack.X, pTrack.Y));
                rows.Add(new RadialRow(i, item.Label, valueText, colorIndex, frame.RowsX, ChartGeometry.Clean(frame.RowsTop + i * frame.RowPitch), frame.RowsWidth, frame.RowHeight));
            }
        }
        return new RadialChartPlan(
            width, frame.Height, frame.Diameter, frame.Cx, frame.Cy, outerRadius, innerRadius, ChartGeometry.MarkGap, maxValue, MaxSweep, frame.LegendPosition, rings, rows);
    }
}
