using System;
using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// The bars and value labels of a vertical or horizontal bar chart as they are collected, with the stacking rule both
/// share: positive values stack on the plus side of zero and negative ones on the minus side, a 2 wide seam between
/// neighbours, and only the outermost bar of each stack has the rounded end.
internal sealed class BarMarks
{
    private const double ValueLabelGap = 5, ValueLabelAbove = 4, ValueLabelBelow = 10, ValueLabelBaseline = 3.5;

    private readonly bool horizontal;
    private readonly bool showValueLabels;

    public BarMarks(bool horizontal, bool showValueLabels)
    {
        this.horizontal = horizontal;
        this.showValueLabels = showValueLabels;
    }

    /// The values an axis must cover: each category's positive and negative sums when stacked, else every value.
    public static List<double> ScaleInputs(IReadOnlyList<ChartSeriesData> series, int labelCount, bool stacked)
    {
        var inputs = new List<double>();
        if (stacked)
        {
            for (int i = 0; i < labelCount; i++)
            {
                double pos = 0, neg = 0;
                foreach (var s in series)
                {
                    if (s.Values[i] is not { } v) continue;
                    if (v >= 0) pos += v;
                    else neg += v;
                }
                inputs.Add(pos);
                inputs.Add(neg);
            }
            return inputs;
        }
        foreach (var s in series)
            for (int i = 0; i < labelCount; i++)
                if (s.Values[i] is { } v) inputs.Add(v);
        return inputs;
    }

    public List<BarMark> Bars { get; } = [];

    public List<BarValueLabel> ValueLabels { get; } = [];

    /// Adds a bar (and its value label when the chart shows them).
    public void Push(int k, int i, string seriesName, string label, double v, double bx, double by, double bw, double bh, string roundedEnd)
    {
        int barIndex = Bars.Count;
        string text = ChartNumbers.Value(v);
        Bars.Add(new BarMark(k, i, seriesName, label, v, text, k % ChartGeometry.ColorRing, bx, by, bw, bh, roundedEnd, ChartGeometry.Radii(roundedEnd, bw, bh)));
        if (!showValueLabels) return;
        if (horizontal)
        {
            ValueLabels.Add(new BarValueLabel(
                barIndex, text, ChartGeometry.Clean(v >= 0 ? bx + bw + ValueLabelGap : bx - ValueLabelGap),
                ChartGeometry.Clean(by + bh / 2 + ValueLabelBaseline), v >= 0 ? "start" : "end"));
        }
        else
        {
            ValueLabels.Add(new BarValueLabel(
                barIndex, text, ChartGeometry.Clean(bx + bw / 2),
                ChartGeometry.Clean(v >= 0 ? by - ValueLabelAbove : by + bh + ValueLabelBelow), "middle"));
        }
    }

    /// Adds the stacked bars of category `i`. `fixedPos` is the bar's place across the stacking direction and
    /// `thickness` its size there; `coordOf` maps a value to the coordinate along the stacking direction.
    public void AppendStacked(
        IReadOnlyList<ChartSeriesData> series, IReadOnlyList<string> labels, int i, double fixedPos, double thickness, Func<double, double> coordOf, double zeroCoord)
    {
        var positive = new List<(int K, double V)>();
        var negative = new List<(int K, double V)>();
        var zero = new List<(int K, double V)>();
        for (int k = 0; k < series.Count; k++)
        {
            double? v = series[k].Values[i];
            if (v is not { } value) continue;
            if (value > 0) positive.Add((k, value));
            else if (value < 0) negative.Add((k, value));
            else zero.Add((k, value));
        }
        if (positive.Count == 0 && negative.Count == 0 && zero.Count > 0)
        {
            int fk = zero[0].K;
            if (horizontal) Push(fk, i, series[fk].Category, labels[i], 0, zeroCoord, fixedPos, 0, thickness, ChartEnds.Right);
            else Push(fk, i, series[fk].Category, labels[i], 0, fixedPos, zeroCoord, thickness, 0, ChartEnds.Top);
        }
        EmitStack(positive, true, series, labels, i, fixedPos, thickness, coordOf);
        EmitStack(negative, false, series, labels, i, fixedPos, thickness, coordOf);
    }

    private void EmitStack(
        List<(int K, double V)> entries, bool positive, IReadOnlyList<ChartSeriesData> series, IReadOnlyList<string> labels, int i,
        double fixedPos, double thickness, Func<double, double> coordOf)
    {
        double acc = 0;
        for (int m = 0; m < entries.Count; m++)
        {
            var (k, v) = entries[m];
            double v0 = acc, v1 = acc + v;
            acc = v1;
            double c0 = coordOf(v0), c1 = coordOf(v1);
            double rawLo = Math.Min(c0, c1), rawHi = Math.Max(c0, c1), rawSpan = rawHi - rawLo;
            bool growsTowardHigh = horizontal ? positive : !positive;
            double trimLow = (growsTowardHigh ? m > 0 : m < entries.Count - 1) && rawSpan > ChartGeometry.MarkGap ? ChartGeometry.MarkGap / 2 : 0;
            double trimHigh = (growsTowardHigh ? m < entries.Count - 1 : m > 0) && rawSpan > ChartGeometry.MarkGap ? ChartGeometry.MarkGap / 2 : 0;
            double start = ChartGeometry.Clean(rawLo + trimLow);
            double span = ChartGeometry.Clean(Math.Max(0, rawHi - trimHigh - start));
            bool outer = m == entries.Count - 1;
            string end = !outer ? ChartEnds.None : horizontal ? (positive ? ChartEnds.Right : ChartEnds.Left) : (positive ? ChartEnds.Top : ChartEnds.Bottom);
            if (horizontal) Push(k, i, series[k].Category, labels[i], v, start, fixedPos, span, thickness, end);
            else Push(k, i, series[k].Category, labels[i], v, fixedPos, start, thickness, span, end);
        }
    }
}
