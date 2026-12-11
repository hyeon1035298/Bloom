using System;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Board.Design;

/// One candidate colour adjustment produced by ContrastFixer.
internal readonly record struct ContrastCandidate(
    Color Foreground,
    Color Background,
    double DeltaL,
    double OkLabDistance,
    double AchievedScore,
    bool UsedFallback);

/// Both single-side adjustment candidates (foreground-adjusted and background-adjusted) for a contrast target.
internal readonly record struct ContrastFixResult(
    bool AlreadySatisfied,
    ContrastCandidate? AdjustForeground,
    ContrastCandidate? AdjustBackground);

/// Hue-preserving OKLCH binary search that finds the minimum lightness shift (smallest OKLab distance) for either
/// foreground or background to meet a target WCAG 2.1 contrast ratio or APCA |Lc| threshold.
internal static class ContrastFixer
{
    private const int SearchSteps = 26;
    private const double HueChromaThreshold = 0.02;
    private const double CollapsedChromaThreshold = 0.005;

    /// Finds minimal lightness adjustments to meet a WCAG 2.1 contrast ratio (e.g. 3.0, 4.5, 7.0).
    public static ContrastFixResult FixForWcag(Color foreground, Color background, double minRatio = ContrastGrade.Aa)
    {
        if (minRatio <= 1.0)
        {
            double score = WcagScore(foreground, background);
            var same = new ContrastCandidate(foreground, background, 0.0, 0.0, score, false);
            return new ContrastFixResult(true, same, same);
        }
        return Fix(foreground, background, minRatio, WcagScore);
    }

    /// Finds minimal lightness adjustments to meet an APCA |Lc| threshold (e.g. 45, 60, 75, 90).
    public static ContrastFixResult FixForApca(Color foreground, Color background, double minAbsLc = ApcaContrast.NormalMin)
    {
        if (minAbsLc <= 0.0)
        {
            double score = ApcaScore(foreground, background);
            var same = new ContrastCandidate(foreground, background, 0.0, 0.0, score, false);
            return new ContrastFixResult(true, same, same);
        }
        return Fix(foreground, background, minAbsLc, ApcaScore);
    }

    private static double WcagScore(Color fg, Color bg) => ColorBook.Contrast(ColorPair.Over(fg, bg), bg);

    private static double ApcaScore(Color fg, Color bg) => Math.Abs(ApcaContrast.ComputeLc(fg, bg));

    private static ContrastFixResult Fix(Color foreground, Color background, double target, Func<Color, Color, double> scorer)
    {
        double current = scorer(foreground, background);
        if (current >= target)
        {
            var same = new ContrastCandidate(foreground, background, 0.0, 0.0, current, false);
            return new ContrastFixResult(true, same, same);
        }

        var fgCandidate = SearchSide(foreground, background, adjustForeground: true, target, scorer);
        var bgCandidate = SearchSide(foreground, background, adjustForeground: false, target, scorer);
        return new ContrastFixResult(false, fgCandidate, bgCandidate);
    }

    private static ContrastCandidate? SearchSide(
        Color foreground,
        Color background,
        bool adjustForeground,
        double target,
        Func<Color, Color, double> scorer)
    {
        var moving = adjustForeground ? foreground : background;
        var (l0, c0, h0) = Oklch.From(moving);

        var darker = SearchDirection(foreground, background, adjustForeground, moving, l0, c0, h0, targetLightness: 0.0, target, scorer);
        var lighter = SearchDirection(foreground, background, adjustForeground, moving, l0, c0, h0, targetLightness: 1.0, target, scorer);

        if (darker is null) return lighter;
        if (lighter is null) return darker;

        if (darker.Value.OkLabDistance < lighter.Value.OkLabDistance) return darker;
        if (lighter.Value.OkLabDistance < darker.Value.OkLabDistance) return lighter;
        return Math.Abs(darker.Value.DeltaL) <= Math.Abs(lighter.Value.DeltaL) ? darker : lighter;
    }

    private static ContrastCandidate? SearchDirection(
        Color foreground,
        Color background,
        bool adjustForeground,
        Color moving,
        double l0,
        double c0,
        double h0,
        double targetLightness,
        double target,
        Func<Color, Color, double> scorer)
    {
        var extremeColor = WithAlpha(Oklch.To(targetLightness, c0, h0), moving.A);
        double extremeScore = EvaluateSide(foreground, background, adjustForeground, extremeColor, scorer);
        if (extremeScore < target) return null;

        Color bestColor = extremeColor;
        double bestScore = extremeScore;
        double bestDist = Oklch.Distance(moving, extremeColor);
        double bestDeltaL = Oklch.From(extremeColor).l - l0;

        double passL = targetLightness;
        double failL = l0;

        for (int i = 0; i < SearchSteps; i++)
        {
            double mid = (passL + failL) * 0.5;
            var midColor = WithAlpha(Oklch.To(mid, c0, h0), moving.A);
            double midScore = EvaluateSide(foreground, background, adjustForeground, midColor, scorer);
            if (midScore >= target)
            {
                passL = mid;
                double dist = Oklch.Distance(moving, midColor);
                double deltaL = Oklch.From(midColor).l - l0;
                if (dist < bestDist || (dist == bestDist && Math.Abs(deltaL) < Math.Abs(bestDeltaL)))
                {
                    bestColor = midColor;
                    bestScore = midScore;
                    bestDist = dist;
                    bestDeltaL = deltaL;
                }
            }
            else
            {
                failL = mid;
            }
        }

        bool usedFallback = c0 >= HueChromaThreshold && Oklch.From(bestColor).c < CollapsedChromaThreshold;
        var outFg = adjustForeground ? bestColor : foreground;
        var outBg = adjustForeground ? background : bestColor;
        return new ContrastCandidate(outFg, outBg, bestDeltaL, bestDist, bestScore, usedFallback);
    }

    private static double EvaluateSide(Color foreground, Color background, bool adjustForeground, Color candidate, Func<Color, Color, double> scorer) =>
        adjustForeground ? scorer(candidate, background) : scorer(foreground, candidate);

    private static Color WithAlpha(Color rgb, byte alpha) => alpha == 255 ? rgb : Color.FromArgb(alpha, rgb.R, rgb.G, rgb.B);
}
