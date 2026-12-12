using System;
using System.Linq;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The colours of a chart's series, in the theme shown: the first is the accent as it is now, then the accent presets
/// in the order rose, lavender, tangerine, sky, mint, lemon, going on from the accent's own place in that ring. Colour
/// follows a series' place, never its size. A colour the ring does not have (gray, one the user picked) is the first
/// and the ring follows from rose; a picked colour leaves out the ring colour whose hue is nearest to it.
internal static class LiveCardChartPalette
{
    /// How many series colours there are (a seventh series takes the first again).
    public const int Size = 6;

    private static readonly string[] Ring = ["rose", "lavender", "tangerine", "sky", "mint", "lemon"];

    private const double HalfTurn = 180, FullTurn = 360;

    /// The series colours, first to last.
    public static Color[] Colors()
    {
        bool dark = Theme.P.Dark;
        var first = Theme.P.Accent.Color;
        var accent = Accents.Current;
        var ring = Ring.Select(key => Accents.Find(key)!).ToList();
        var rest = new Color[Size - 1];
        int at = ring.FindIndex(p => p.Key == (accent?.Key ?? "rose"));
        if (at >= 0)
        {
            for (int i = 0; i < rest.Length; i++) rest[i] = Accents.Swatch(ring[(at + 1 + i) % ring.Count], dark);
        }
        else
        {
            var left = ring.ToList();
            if (accent is { Gray: false })
            {
                double hue = Hsl.From(first).h;
                left.Remove(ring.OrderBy(p => HueGap(p.Hue, hue)).First());
            }
            for (int i = 0; i < rest.Length; i++) rest[i] = Accents.Swatch(left[i], dark);
        }
        return [first, .. rest];
    }

    /// The same colours as frozen brushes.
    public static Brush[] Brushes() =>
        Colors().Select(c =>
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            return (Brush)brush;
        }).ToArray();

    /// The distance between two hues in degrees, round the circle.
    private static double HueGap(double a, double b)
    {
        double gap = Math.Abs(a - b) % FullTurn;
        return gap > HalfTurn ? FullTurn - gap : gap;
    }
}
