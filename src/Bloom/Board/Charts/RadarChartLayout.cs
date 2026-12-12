using System;
using System.Collections.Generic;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Charts;

/// RadarChart(labels, series): one axis per label (3 to 8) on one shared scale that starts at 0; below 0 and missing
/// values are 0. Labels wider than 64 are cut with an ellipsis; the radius leaves room for the widest.
internal static class RadarChartLayout
{
    private const double MaxLabelWidth = 64, LabelGap = 8, MaxRadius = 100, MinRadius = 16, DotRadius = 2.5, FillOpacity = 0.16, StrokeWidth = 2;
    private const double TopSpace = 20, BottomSpace = 38, CompactRadius = 60;
    private const string Ellipsis = "…";

    private readonly record struct Cut(string Text, bool Truncated, int Length);

    public static RadarChartPlan Build(IReadOnlyDictionary<string, OpenUiValue> args, double width, Func<string, double> measure)
    {
        width = ChartGeometry.SafeWidth(width);
        measure = ChartMeasure.Guard(measure);
        var labels = ChartInput.Labels(ChartInput.Get(args, "labels"), ChartLimits.RadarAxes);
        var series = ChartInput.Series(ChartInput.Get(args, "series"), ChartLimits.RadarSeries, labels.Count);
        var legend = ChartFrame.Legend(series.ConvertAll(s => s.Category), width, measure);

        if (labels.Count < ChartLimits.RadarAxesMin)
        {
            double fallback = Math.Min(MaxRadius, Math.Max(MinRadius, ChartGeometry.Clean(width / 2 - LabelGap)));
            return new RadarChartPlan(
                width, ChartGeometry.Clean(legend.Height + ChartGeometry.Round(2 * fallback + BottomSpace)), true, ChartGeometry.Clean(width / 2),
                ChartGeometry.Clean(legend.Height + TopSpace + fallback), fallback, MaxLabelWidth, DotRadius, FillOpacity, StrokeWidth, legend,
                ChartScale.Nice(0, 4, 4), [], [], []);
        }

        double widest = 0;
        var cuts = new List<Cut>(labels.Count);
        foreach (string label in labels)
        {
            var cut = CutToWidth(label, MaxLabelWidth, measure);
            widest = Math.Max(widest, Math.Min(MaxLabelWidth, Math.Ceiling(measure(cut.Text))));
            cuts.Add(cut);
        }

        double radius = ChartGeometry.Clean(Math.Min(MaxRadius, Math.Max(MinRadius, width / 2 - widest - LabelGap)));
        double cx = ChartGeometry.Clean(width / 2), cy = ChartGeometry.Clean(legend.Height + TopSpace + radius);
        double height = ChartGeometry.Clean(legend.Height + ChartGeometry.Round(2 * radius + BottomSpace));

        var drawn = new List<double>();
        foreach (var s in series)
            for (int i = 0; i < labels.Count; i++)
                drawn.Add(s.Values[i] is { } v && v > 0 ? v : 0);
        var scale = ChartScale.FromZero(drawn, radius < CompactRadius ? 2 : 4);
        int axisCount = labels.Count;

        var axes = new List<RadarAxis>(axisCount);
        for (int i = 0; i < axisCount; i++)
        {
            double angle = ChartGeometry.Clean(i * 360.0 / axisCount);
            var (cos, sin) = ChartGeometry.UnitTrig(angle);
            var tip = ChartGeometry.Polar(cx, cy, radius, angle);
            var at = ChartGeometry.Polar(cx, cy, radius + LabelGap, angle);
            axes.Add(new RadarAxis(
                i, labels[i], cuts[i].Text, cuts[i].Truncated, cuts[i].Length, angle, tip.X, tip.Y, at.X,
                ChartGeometry.Clean(at.Y + (sin < -0.2 ? -2 : sin > 0.2 ? 9 : 3.5)), Math.Abs(cos) < 0.2 ? "middle" : cos > 0 ? "start" : "end"));
        }

        var rings = new List<RadarRing>();
        foreach (double t in scale.Ticks)
        {
            if (t <= 0) continue;
            double ringRadius = ChartGeometry.Clean(t / scale.Max * radius);
            var points = new List<ChartPoint>(axisCount);
            foreach (var axis in axes) points.Add(ChartGeometry.Polar(cx, cy, ringRadius, axis.Angle));
            rings.Add(new RadarRing(t, ChartNumbers.Value(t), ringRadius, t == scale.Max, ChartGeometry.Clean(cx - 4), ChartGeometry.Clean(cy - ringRadius + 3.5), points));
        }

        var outSeries = new List<RadarSeriesPlan>(series.Count);
        for (int k = 0; k < series.Count; k++)
        {
            var vertices = new List<RadarVertex>(axisCount);
            foreach (var axis in axes)
            {
                double? raw = series[k].Values[axis.Index];
                bool hasValue = raw is not null;
                double clamped = raw is > 0 ? raw.Value : 0;
                double vr = ChartGeometry.Clean(clamped / scale.Max * radius);
                var pt = ChartGeometry.Polar(cx, cy, vr, axis.Angle);
                vertices.Add(new RadarVertex(
                    axis.Index, axis.Label, hasValue, raw ?? 0, clamped, raw is { } r ? ChartNumbers.Value(r) : "", axis.Angle, vr, pt.X, pt.Y));
            }
            outSeries.Add(new RadarSeriesPlan(k, series[k].Category, k % ChartGeometry.ColorRing, vertices));
        }
        return new RadarChartPlan(width, height, false, cx, cy, radius, MaxLabelWidth, DotRadius, FillOpacity, StrokeWidth, legend, scale, axes, rings, outSeries);
    }

    /// The longest start of `label` that, with an ellipsis, fits in `maxPx`; the label itself when it fits.
    private static Cut CutToWidth(string label, double maxPx, Func<string, double> measure)
    {
        if (measure(label) <= maxPx) return new Cut(label, false, label.Length);
        if (measure(Ellipsis) > maxPx) return new Cut("", true, 0);
        for (int len = label.Length - 1; len >= 0; len--)
        {
            if (len > 0 && char.IsHighSurrogate(label[len - 1])) continue;
            string candidate = label[..len] + Ellipsis;
            if (measure(candidate) <= maxPx) return new Cut(candidate, true, candidate.Length);
        }
        return new Cut(Ellipsis, true, 1);
    }
}
