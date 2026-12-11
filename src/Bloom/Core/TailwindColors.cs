using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Media;

namespace Bloom.Core;

/// Tailwind CSS v4's default colours (MIT, third_party\TailwindCSS): "blue-500" and the rest, 26 families of 11 shades,
/// from its theme.css as published (Assets\tailwind-colors.tsv, OKLCH). Read the first time one is asked for. A shade
/// sRGB cannot show is brought in as CSS does (Oklch.Map), as a browser draws it.
internal static class TailwindColors
{
    private static readonly Lazy<(List<(string name, Color color, (double l, double a, double b) lab)> list, Dictionary<string, int> index)> all = new(Read);

    /// The opacity a token may carry after a slash ("blue-500/50"), in percent.
    private const int MaxOpacity = 100;

    /// Within this OKLab distance (Nearest) a colour is the token's to the eye: 0.02 is the just noticeable difference
    /// CSS Color 4's gamut mapping uses. Farther, the token is only the nearest one (neighbouring shades of a family are
    /// 0.07 apart at the median and nine in ten at least 0.04, so a colour half way between two is well past it).
    public const double Close = 0.02;

    /// The colour of a token ("blue-500", "Slate-950", "emerald-400/50" with 50% opacity in its alpha); null otherwise.
    public static Color? Find(ReadOnlySpan<char> token)
    {
        int dash = token.IndexOf('-');
        if (dash <= 0 || dash == token.Length - 1 || !char.IsAsciiDigit(token[dash + 1])) return null; // no shade: no lookup
        byte alpha = 255;
        int slash = token.IndexOf('/');
        if (slash >= 0)
        {
            if (!int.TryParse(token[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int opacity) || opacity > MaxOpacity) return null;
            alpha = (byte)Math.Round(opacity * 255.0 / MaxOpacity);
            token = token[..slash];
        }
        var (list, index) = all.Value;
        if (!index.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out int i)) return null;
        var c = list[i].color;
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }

    /// The token nearest the colour and how far it is (OKLab, to the shade as sRGB shows it, so a colour taken from a
    /// token is 0 from it); null when the list did not read.
    public static (string name, double distance)? Nearest(Color c)
    {
        var (list, _) = all.Value;
        if (list.Count == 0) return null;
        var (l, a, b) = Oklch.Lab(c);
        int best = 0;
        double bestSq = double.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i].lab;
            double sq = (p.l - l) * (p.l - l) + (p.a - a) * (p.a - a) + (p.b - b) * (p.b - b);
            if (sq < bestSq) (best, bestSq) = (i, sq);
        }
        return (list[best].name, Math.Sqrt(bestSq));
    }

    private static (List<(string, Color, (double, double, double))>, Dictionary<string, int>) Read()
    {
        var list = new List<(string, Color, (double, double, double))>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        using var stream = EmbeddedFile.Open("Bloom.Assets.tailwind-colors.tsv");
        if (stream is null) return (list, index);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            if (f.Length < 4 || !Num(f[1], out double l) || !Num(f[2], out double ch) || !Num(f[3], out double h)) continue;
            var color = Oklch.Map(l, ch, h);
            index[f[0]] = list.Count;
            list.Add((f[0], color, Oklch.Lab(color)));
        }
        return (list, index);
    }

    private static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
