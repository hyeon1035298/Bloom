using System;
using System.Collections.Generic;

namespace Bloom.Board.Charts;

/// Nice axis scales: steps of 1, 2 or 5 times a power of ten, at most `targetSteps` + 1 ticks.
internal static class ChartScale
{
    private const int DefaultSteps = 4;
    private static readonly double[] Mantissas = [1, 2, 5];

    /// Ticks covering [low, high].
    public static ChartScaleResult Nice(double low, double high, double targetSteps = DefaultSteps)
    {
        int wanted = Steps(targetSteps);
        double lo = double.IsFinite(low) ? low : 0, hi = double.IsFinite(high) ? high : wanted;
        if (lo > hi) (lo, hi) = (hi, lo);
        if (lo == hi)
        {
            if (lo == 0) hi = wanted;
            else
            {
                double pad = Math.Abs(lo) * 0.2;
                lo -= pad;
                hi += pad;
            }
        }
        double raw = (hi - lo) / wanted;
        int exp = (int)Math.Floor(Math.Log10(raw));
        double unit = raw / Math.Pow(10, exp);
        int mIdx;
        if (unit <= 1) mIdx = 0;
        else if (unit <= 2) mIdx = 1;
        else if (unit <= 5) mIdx = 2;
        else
        {
            exp += 1;
            mIdx = 0;
        }

        var bounds = BoundsOf(lo, hi, Mantissas[mIdx], exp);
        while (bounds.EndIdx - bounds.StartIdx > wanted)
        {
            if (++mIdx >= Mantissas.Length)
            {
                mIdx = 0;
                exp += 1;
            }
            bounds = BoundsOf(lo, hi, Mantissas[mIdx], exp);
        }
        double endIdx = bounds.EndIdx <= bounds.StartIdx ? bounds.StartIdx + 1 : bounds.EndIdx;
        double mantissa = Mantissas[mIdx];
        var ticks = new List<double>();
        for (double i = bounds.StartIdx; i <= endIdx; i++) ticks.Add(TickAt(i, mantissa, exp, bounds.Step, bounds.Denominator));
        return new ChartScaleResult(ticks[0], ticks[^1], ChartGeometry.Clean(bounds.Step), ticks);
    }

    /// Ticks covering the values and 0, for bars, stacked areas and the radar; 0 to `targetSteps` when there are none.
    public static ChartScaleResult FromZero(IEnumerable<double> values, double targetSteps = DefaultSteps)
    {
        int wanted = Steps(targetSteps);
        double lo = 0, hi = 0;
        foreach (double v in values)
        {
            if (!double.IsFinite(v)) continue;
            if (v < lo) lo = v;
            if (v > hi) hi = v;
        }
        return lo == 0 && hi == 0 ? Nice(0, wanted, wanted) : Nice(lo, hi, wanted);
    }

    /// Ticks fitted to the range of the values, for lines and scatter plots. A constant value gets 20% either side
    /// (-2 to 2 for 0); no values give 0 to `targetSteps`.
    public static ChartScaleResult Fit(IEnumerable<double> values, double targetSteps = DefaultSteps)
    {
        int wanted = Steps(targetSteps);
        bool any = false;
        double lo = 0, hi = 0;
        foreach (double v in values)
        {
            if (!double.IsFinite(v)) continue;
            double c = ChartGeometry.Clean(v);
            if (!any)
            {
                lo = hi = c;
                any = true;
                continue;
            }
            if (c < lo) lo = c;
            if (c > hi) hi = c;
        }
        if (!any) return Nice(0, wanted, wanted);
        if (lo != hi) return Nice(lo, hi, wanted);
        if (lo == 0) return Nice(-2, 2, wanted);
        double pad = Math.Abs(lo) * 0.2;
        return Nice(lo - pad, hi + pad, wanted);
    }

    private static int Steps(double targetSteps) => double.IsFinite(targetSteps) && targetSteps >= 1 ? Math.Max(1, (int)Math.Floor(targetSteps)) : DefaultSteps;

    /// The step and the first and last step indexes covering [low, high]. For a step below 1 the indexes come from
    /// dividing by the power of ten (`Denominator`) so ticks like 0.3 do not drift to 0.30000000000000004.
    private static (double Step, double StartIdx, double EndIdx, double Denominator) BoundsOf(double low, double high, double mantissa, int exp)
    {
        if (exp < 0 && exp >= -15)
        {
            double denom = Math.Pow(10, -exp);
            return (mantissa / denom, Math.Floor(low * denom / mantissa + 1e-12), Math.Ceiling(high * denom / mantissa - 1e-12), denom);
        }
        double step = mantissa * Math.Pow(10, exp);
        return (step, Math.Floor(low / step + 1e-12), Math.Ceiling(high / step - 1e-12), 0);
    }

    private static double TickAt(double idx, double mantissa, int exp, double step, double denom)
    {
        if (idx == 0) return 0;
        if (denom > 0) return ChartGeometry.Clean(idx * mantissa / denom);
        if (exp >= 0 && exp <= 15) return ChartGeometry.Clean(idx * mantissa * Math.Pow(10, exp));
        return ChartGeometry.Clean(idx * step);
    }
}
