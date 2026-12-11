using System;
using System.Collections.Generic;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Board.Design;

/// One step of an 11-step tonal ramp (50 through 950).
internal readonly record struct TonalStop(int Step, Color Color);

/// Semantic surface, text, border and accent tokens derived from a tonal scale for one theme polarity.
internal readonly record struct SemanticTokens(
    Color Background,
    Color Surface,
    Color Border,
    Color Text,
    Color TextMuted,
    Color Accent,
    Color AccentInk);

/// An 11-step OKLCH tonal scale (50–950) anchored at an exact seed colour (ΔE = 0 at its closest lightness step),
/// fitted along the seed hue's sRGB gamut boundary with a smooth chroma bell-curve and light/dark semantic tokens.
internal sealed class TonalScale
{
    public static readonly int[] StepNumbers = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];

    /// Target OKLCH lightness anchors from pale 50 to deep 950.
    private static readonly double[] AnchorLightness = [0.975, 0.940, 0.875, 0.795, 0.700, 0.605, 0.515, 0.425, 0.335, 0.245, 0.175];

    /// Below this OKLCH chroma a seed is treated as neutral gray so steps stay achromatic.
    private const double NeutralChroma = 0.005;

    /// Upper bound on reconstructed peak chroma so vivid mid-tones stay well behaved.
    private const double MaxPeakChroma = 0.32;

    /// Minimum bell weight used when inferring peak chroma from a near-white or near-black seed.
    private const double MinBellDivisor = 0.35;

    private readonly Color[] colors;

    private TonalScale(Color seed, int seedIndex, Color[] colors, SemanticTokens light, SemanticTokens dark)
    {
        Seed = seed;
        SeedStep = StepNumbers[seedIndex];
        this.colors = colors;
        var stops = new TonalStop[StepNumbers.Length];
        for (int i = 0; i < StepNumbers.Length; i++) stops[i] = new TonalStop(StepNumbers[i], colors[i]);
        Stops = stops;
        Light = light;
        Dark = dark;
    }

    public Color Seed { get; }

    public int SeedStep { get; }

    public IReadOnlyList<TonalStop> Stops { get; }

    public SemanticTokens Light { get; }

    public SemanticTokens Dark { get; }

    public Color this[int step]
    {
        get
        {
            int index = Array.IndexOf(StepNumbers, step);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(step), step, "Expected a tonal step from 50 to 950.");
            return colors[index];
        }
    }

    /// Generates an 11-step OKLCH tonal scale keeping `seed` verbatim at its nearest lightness anchor.
    public static TonalScale FromSeed(Color seed)
    {
        var opaqueSeed = Color.FromRgb(seed.R, seed.G, seed.B);
        var (seedL, seedC, seedH) = Oklch.From(opaqueSeed);
        int seedIndex = ClosestAnchorIndex(seedL);
        bool neutral = seedC < NeutralChroma;
        double peakChroma = neutral ? 0.0 : Math.Min(MaxPeakChroma, Math.Max(seedC, seedC / Math.Max(MinBellDivisor, ChromaBell(seedL))));

        var ramp = new Color[StepNumbers.Length];
        double topL = AnchorLightness[0];
        double bottomL = AnchorLightness[^1];
        double anchorSeedL = AnchorLightness[seedIndex];

        for (int i = 0; i < StepNumbers.Length; i++)
        {
            if (i == seedIndex)
            {
                ramp[i] = opaqueSeed;
                continue;
            }
            double l;
            if (i < seedIndex)
            {
                double t = (AnchorLightness[i] - anchorSeedL) / (topL - anchorSeedL);
                l = seedL + (topL - seedL) * t;
            }
            else
            {
                double t = (anchorSeedL - AnchorLightness[i]) / (anchorSeedL - bottomL);
                l = seedL - (seedL - bottomL) * t;
            }
            l = Math.Clamp(l, 0.0, 1.0);
            double chroma = neutral ? 0.0 : peakChroma * ChromaBell(l);
            ramp[i] = Oklch.To(l, chroma, seedH);
        }

        var light = BuildLightTokens(ramp);
        var dark = BuildDarkTokens(ramp);
        return new TonalScale(opaqueSeed, seedIndex, ramp, light, dark);
    }

    private static int ClosestAnchorIndex(double lightness)
    {
        int best = 0;
        double bestGap = Math.Abs(AnchorLightness[0] - lightness);
        for (int i = 1; i < AnchorLightness.Length; i++)
        {
            double gap = Math.Abs(AnchorLightness[i] - lightness);
            if (gap < bestGap)
            {
                bestGap = gap;
                best = i;
            }
        }
        return best;
    }

    /// Smooth chroma envelope peaking near mid-lightness and tapering toward pale 50 and deep 950.
    private static double ChromaBell(double lightness)
    {
        double u = Math.Clamp((lightness - 0.06) / 0.94, 0.04, 0.96);
        return Math.Sin(Math.PI * u);
    }

    private static SemanticTokens BuildLightTokens(Color[] ramp)
    {
        var accent = ramp[6]; // 600
        return new SemanticTokens(
            Background: ramp[0], // 50
            Surface: ramp[1], // 100
            Border: ramp[3], // 300
            Text: ramp[10], // 950
            TextMuted: ramp[7], // 700
            Accent: accent,
            AccentInk: PickInk(accent, ramp[10]));
    }

    private static SemanticTokens BuildDarkTokens(Color[] ramp)
    {
        var accent = ramp[4]; // 400
        return new SemanticTokens(
            Background: ramp[10], // 950
            Surface: ramp[9], // 900
            Border: ramp[7], // 700
            Text: ramp[0], // 50
            TextMuted: ramp[3], // 300
            Accent: accent,
            AccentInk: PickInk(accent, ramp[10]));
    }

    private static Color PickInk(Color accent, Color darkInk)
    {
        var white = Color.FromRgb(255, 255, 255);
        return ColorBook.Contrast(white, accent) >= ColorBook.Contrast(darkInk, accent) ? white : darkInk;
    }
}
