using System;
using System.Linq;
using Bloom.Ai;

namespace Bloom.Ui;

/// What moves on the token sheet (TokenSheet) at one moment: the tokens of each kind as its numbers say them, the part of the
/// meter each kind fills, and how high each bar is as a part of the highest one's.
internal sealed record TokenFrame(double[] Counts, double[] Parts, double[] Bars)
{
    /// How long the parts of the meter, the numbers and the bars take, in milliseconds. The numbers of the last 24 hours take
    /// longer: they come from those of days.
    private const double PartsMs = 620, CountsMs = 580, DayCountsMs = 920, BarsMs = 465;

    /// The part of the bars' time over which one after another starts.
    private const double Spread = 0.28;

    /// Numbers alike to this part of themselves look the same.
    private const double Alike = 1e-6;

    /// `view` at rest; its whole meter stands for `reach` tokens.
    public static TokenFrame Of(TokenView view, long reach)
    {
        double[] counts = [.. TokenViews.CountsOf(view.Sum).Select(c => (double)c)];
        double highest = Math.Max(1, view.Bars.Count == 0 ? 0 : view.Bars.Max(b => b.Counts.Total));
        return new(counts, [.. counts.Select(c => c / Math.Max(1, reach))], [.. view.Bars.Select(b => b.Counts.Total / highest)]);
    }

    public bool Same(TokenFrame other) => Near(Counts, other.Counts) && Near(Parts, other.Parts) && Near(Bars, other.Bars);

    private static bool Near(double[] a, double[] b) => a.Length == b.Length && a.Zip(b).All(p => Math.Abs(p.First - p.Second) <= Alike * Math.Max(1, Math.Abs(p.First)));

    /// The way from `last` to this one, for a view of `period`.
    public (double Ms, Func<double, TokenFrame> At)? From(TokenFrame last, TokenPeriod period)
    {
        if (Same(last)) return null;
        double counts = period == TokenPeriod.Day ? DayCountsMs : CountsMs, all = Math.Max(PartsMs, counts);
        // another period has another number of bars: each starts as high as what stood where it does
        double[] before = [.. Bars.Select((_, i) => last.Bars.Length == 0 ? 0 : last.Bars[i * last.Bars.Length / Bars.Length])];
        return (all, t =>
        {
            double ms = t * all, count = TokenCurve.Count(ms / counts), part = TokenCurve.Count(ms / PartsMs), bar = ms / BarsMs;
            return new(Between(last.Counts, Counts, count), Between(last.Parts, Parts, part),
                [.. Bars.Select((to, i) => before[i] + (to - before[i]) * TokenCurve.Settle((bar - Spread * i / Bars.Length) / (1 - Spread)))]);
        }
        );
    }

    private static double[] Between(double[] from, double[] to, double t) => [.. to.Select((v, i) => from[i] + (v - from[i]) * t)];
}
