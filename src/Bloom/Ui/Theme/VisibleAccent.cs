using System;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// 보이게 맞추기 (Accents.MakeVisible): the accent moved in OKLCH lightness only, its OKLCH hue and chroma held (chroma
/// lowered only where sRGB cannot show it at that lightness), until both colours of the pair stand out from their
/// grounds (Accents.MinContrast). A colour too pale for the light ground is darkened to the lightest one that clears
/// it; one whose dark-theme colour (Accents.DarkOf) is too dark for the dark ground is lifted to the darkest one whose
/// pair clears it. Each edge is found by halving the lightness range, as contrast grows steadily with lightness at a
/// fixed hue and chroma. Stepping HSL lightness at a fixed HSL saturation instead pushed pastels and dark muted colours
/// toward full sRGB chroma and turned their hue.
internal static class VisibleAccent
{
    /// Halvings of the lightness range: 2^-18 of it, far under one byte step.
    private const int Halvings = 18;

    /// Lightness steps of the last resort, a walk from black to white for a colour neither edge serves.
    private const int WalkSteps = 200;

    public static Color Of(Color light)
    {
        if (Accents.Visible(light)) return Color.FromRgb(light.R, light.G, light.B);
        var (l0, c0, h0) = Oklch.From(light);
        Color At(double l) => Oklch.To(l, c0, h0);
        var (dark, onLight) = Accents.Contrasts(light);
        // black always clears the light ground, and white's pair (white) the dark one: each search ends on a colour that passes
        if (onLight < Accents.MinContrast && Edge(At, c => Accents.Contrast(c, Accents.LightGround) >= Accents.MinContrast, l0, 0) is var darker && Accents.Visible(darker)) return darker;
        if (dark < Accents.MinContrast && Edge(At, c => Accents.Contrast(Accents.DarkOf(c), Accents.DarkGround) >= Accents.MinContrast, l0, 1) is var lifted && Accents.Visible(lifted)) return lifted;
        return Walk(At, l0, light);
    }

    /// The colour along lightness from `from` (failing `ok`) toward `to` (passing it) nearest `from` that passes.
    private static Color Edge(Func<double, Color> at, Func<Color, bool> ok, double from, double to)
    {
        double fails = from, passes = to;
        for (int i = 0; i < Halvings; i++)
        {
            double mid = (fails + passes) / 2;
            if (ok(at(mid))) passes = mid;
            else fails = mid;
        }
        return at(passes);
    }

    /// The last resort: of the lightness steps whose pair stands out the one nearest `l0`; with none, the one where the
    /// weaker of the two contrasts is strongest.
    private static Color Walk(Func<double, Color> at, double l0, Color light)
    {
        Color best = light;
        double nearest = double.MaxValue, strongest = -1;
        for (int k = 1; k < WalkSteps; k++)
        {
            double l = (double)k / WalkSteps;
            var c = at(l);
            var (d, li) = Accents.Contrasts(c);
            double weak = Math.Min(d, li);
            if (weak >= Accents.MinContrast)
            {
                if (Math.Abs(l - l0) < nearest)
                {
                    nearest = Math.Abs(l - l0);
                    best = c;
                }
            }
            else if (nearest == double.MaxValue && weak > strongest)
            {
                strongest = weak;
                best = c;
            }
        }
        return best;
    }
}
