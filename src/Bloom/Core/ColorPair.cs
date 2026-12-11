using System;
using System.Globalization;
using System.Windows.Media;

namespace Bloom.Core;

/// Two colours typed to compare: "#E05A8A #FFFFFF", "#E05A8A vs white", "코랄 대 남색". Each side is a colour code
/// (ColorCss) or a colour word (ColorWords); `Coded` when one side is a code, which no ordinary search is. The first is
/// read as the text and the second as the ground: a translucent text is laid on the ground before the ratio is taken.
internal sealed record ColorPair(Color First, Color Second, bool Coded)
{
    /// Longer than two colours anyone types.
    private const int MaxLength = 96;

    /// The words between two colours, spaces around them ("vs", "vs.", "대").
    private static readonly string[] Separators = [" vs ", " vs. ", " 대 "];

    /// The WCAG 2 contrast ratio of the two (ColorBook.Contrast).
    public double Ratio => ColorBook.Contrast(Over(First, Second), Second);

    /// The ratio with two decimals, cut rather than rounded so it never shows a grade's bound it does not reach
    /// (4.499 is "4.49:1", under AA).
    public string RatioText => $"{(Math.Floor(Ratio * 100) / 100).ToString("0.00", CultureInfo.InvariantCulture)}:1";

    public static ColorPair? Read(string text)
    {
        string t = text.Trim();
        if (t.Length < 3 || t.Length > MaxLength) return null;
        foreach (string sep in Separators)
        {
            int at = t.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
            if (at > 0) return Both(t[..at], t[(at + sep.Length)..]);
        }
        // a space outside brackets ("rgb(1 2 3) white"), each one tried: a colour word may hold a space ("sky blue")
        int depth = 0;
        for (int i = 0; i < t.Length; i++)
        {
            if (t[i] == '(') depth++;
            else if (t[i] == ')') depth--;
            else if (t[i] == ' ' && depth == 0 && i > 0 && t[i - 1] != ' ' && Both(t[..i], t[(i + 1)..]) is { } pair) return pair;
        }
        return null;
    }

    private static ColorPair? Both(string a, string b)
    {
        var (first, firstCoded) = One(a);
        if (first is null) return null;
        var (second, secondCoded) = One(b);
        return second is null ? null : new ColorPair(first.Value, second.Value, firstCoded || secondCoded);
    }

    private static (Color?, bool coded) One(string side)
    {
        if (ColorCss.Parse(side) is { } c) return (c, true);
        return (ColorWords.Find(side)?.Color, false);
    }

    /// `top` laid on `ground` by its alpha (the ground taken as opaque).
    private static Color Over(Color top, Color ground)
    {
        if (top.A == 255) return top;
        double k = top.A / 255.0;
        byte Mix(byte t, byte g) => (byte)Math.Round(t * k + g * (1 - k));
        return Color.FromRgb(Mix(top.R, ground.R), Mix(top.G, ground.G), Mix(top.B, ground.B));
    }
}
