using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// SingleStackedBarChart(labels, values): the values above 0 as parts of one bar, with a row of value and percent under
/// it for each part. Parts are not folded.
internal static class SingleStackedBarLayout
{
    private const double BarHeight = 12, RowHeight = 16, RowPitch = 19, RowGap = 3, RowsTopOffset = 20;

    public static SingleStackedBarPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width)
    {
        width = ChartGeometry.SafeWidth(width);
        var rawLabels = ChartInput.Items(ChartInput.Get(args, "labels"));
        var rawValues = ChartInput.Items(ChartInput.Get(args, "values"));
        int pairs = Math.Min(ChartLimits.ChartLabels, Math.Min(rawLabels.Count, rawValues.Count));
        var positive = new List<(string Label, double Value)>();
        double total = 0;
        for (int i = 0; i < pairs; i++)
        {
            if (!ChartInput.IsNumber(rawValues[i]) || !(rawValues[i].Number > 0)) continue;
            double v = ChartGeometry.Clean(rawValues[i].Number);
            positive.Add((ChartInput.Text(rawLabels[i]), v));
            total += v;
        }
        total = ChartGeometry.Clean(total);

        int count = positive.Count;
        double rowsHeight = count > 0 ? count * RowHeight + (count - 1) * RowGap : 0;
        double rowsTop = count > 0 ? RowsTopOffset : BarHeight, height = count > 0 ? RowsTopOffset + rowsHeight : BarHeight;
        double totalGap = count > 1 ? (count - 1) * ChartGeometry.MarkGap : 0;
        double gap = count > 1 && width > totalGap ? ChartGeometry.MarkGap : 0;
        double usable = Math.Max(0, width - (count > 1 ? (count - 1) * gap : 0));

        double x = 0;
        var slices = new List<StackedBarSlice>();
        var rows = new List<StackedBarRow>();
        for (int i = 0; i < count; i++)
        {
            var item = positive[i];
            double share = item.Value / total, segmentWidth = ChartGeometry.Clean(share * usable);
            double left = i == 0 ? ChartGeometry.Clean(Math.Min(Math.Min(ChartGeometry.BarRadius, segmentWidth / 2), BarHeight / 2)) : 0;
            double right = i == count - 1 ? ChartGeometry.Clean(Math.Min(Math.Min(ChartGeometry.BarRadius, segmentWidth / 2), BarHeight / 2)) : 0;
            string valueText = ChartNumbers.Value(item.Value), percentText = ChartNumbers.Percent(item.Value, total);
            int colorIndex = i % ChartGeometry.ColorRing;
            slices.Add(new StackedBarSlice(
                i, item.Label, item.Value, valueText, ChartGeometry.PercentOf(share), percentText, colorIndex, ChartGeometry.Clean(x), 0, segmentWidth, BarHeight,
                new ChartRadii(left, right, right, left)));
            rows.Add(new StackedBarRow(i, item.Label, valueText, percentText, colorIndex, 0, ChartGeometry.Clean(rowsTop + i * RowPitch), width, RowHeight));
            x += segmentWidth + gap;
        }
        return new SingleStackedBarPlan(width, height, BarHeight, ChartGeometry.MarkGap, total, slices, rows);
    }
}
