using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

namespace Bloom.Core;

/// Colours written the way CSS Color 4 writes them: #RGB, #RGBA, #RRGGBB, #RRGGBBAA, rgb(), hsl(), hwb(), lab(), lch(),
/// oklab(), oklch() and color(srgb …), in the comma form (rgb and hsl only) or the space form with "/ alpha", with
/// percentages, angle units and none. A colour sRGB cannot show (lab, lch, oklab, oklch) is brought in as CSS does
/// (Oklch.Map). The alpha is kept in Color.A.
internal static class ColorCss
{
    /// Longer than any colour anyone types: the line is a search, not a colour.
    private const int MaxLength = 96;

    public static Color? Parse(string text)
    {
        var t = text.AsSpan().Trim();
        if (t.Length is 0 or > MaxLength) return null;
        return t[^1] == ')' ? Function(t) : Hex(t);
    }

    /// The colour's HEX, with its alpha as #RRGGBBAA when it has one.
    public static string Hex(Color c) => c.A == 255 ? ColorBook.Hex(c) : $"{ColorBook.Hex(c)}{c.A:X2}";

    /// The colour's alpha as a percentage ("50%").
    public static string Opacity(Color c) => $"{Math.Round(c.A * 100 / 255.0)}%";

    // ── hex ─────────────────────────────────────────────────────────────────────────────────────
    /// With a #: 3, 4, 6 or 8 hex digits. Without one, only 6 that hold both a number and a letter: a word made of the
    /// letters a-f ("facade", "decade", "bead") and a plain number stay searches.
    private static Color? Hex(ReadOnlySpan<char> t)
    {
        bool hash = t[0] == '#';
        var v = hash ? t[1..] : t;
        if (v.Length is not (3 or 4 or 6 or 8)) return null;
        bool digit = false, letter = false;
        foreach (char ch in v)
        {
            if (char.IsAsciiDigit(ch)) digit = true;
            else if (char.IsAsciiHexDigit(ch)) letter = true;
            else return null;
        }
        if (!hash && (v.Length != 6 || !digit || !letter)) return null;
        bool alpha = v.Length is 4 or 8;
        return Color.FromArgb(alpha ? Channel(v, 3) : (byte)255, Channel(v, 0), Channel(v, 1), Channel(v, 2));
    }

    /// The i-th channel of hex digits: one digit each (#RGB, #RGBA, doubled) or two.
    private static byte Channel(ReadOnlySpan<char> v, int i) => v.Length <= 4 ? (byte)(Nibble(v[i]) * 17) : (byte)(Nibble(v[2 * i]) * 16 + Nibble(v[2 * i + 1]));

    private static int Nibble(char ch) => ch <= '9' ? ch - '0' : (ch | 0x20) - 'a' + 10;

    // ── functions ───────────────────────────────────────────────────────────────────────────────
    private static Color? Function(ReadOnlySpan<char> t)
    {
        int open = t.IndexOf('(');
        if (open <= 0) return null;
        string name = t[..open].Trim().ToString().ToLowerInvariant();
        var inner = t[(open + 1)..^1];
        if (inner.IndexOfAny('(', ')') >= 0) return null; // calc() and the like
        if (!Arguments(name, inner, out var args, out string? alphaText, out bool legacy)) return null;
        if (name == "color")
        {
            if (args.Count != 4 || args[0] != "srgb") return null;
            args.RemoveAt(0);
        }
        if (args.Count != 3) return null;
        byte alpha = 255;
        if (alphaText is not null)
        {
            if (!Number(alphaText, legacy, out double a, out bool aPercent)) return null;
            alpha = (byte)Math.Round(Math.Clamp(aPercent ? a / 100 : a, 0, 1) * 255);
        }
        Color? c = name switch
        {
            "rgb" or "rgba" => Rgb(args, legacy),
            "hsl" or "hsla" => Hsl(args, legacy),
            "hwb" => Hwb(args),
            "lab" => Lab(args),
            "lch" => Lch(args),
            "oklab" => OkLab(args),
            "oklch" => OkLch(args),
            "color" => Srgb(args),
            _ => null,
        };
        return c is { } v ? Color.FromArgb(alpha, v.R, v.G, v.B) : null;
    }

    /// The arguments in the comma form ("255, 90, 138, 0.5": rgb and hsl only, no none) or the space form
    /// ("255 90 138 / 50%"); the alpha apart.
    private static bool Arguments(string name, ReadOnlySpan<char> inner, out List<string> args, out string? alpha, out bool legacy)
    {
        args = new List<string>(4);
        alpha = null;
        legacy = inner.IndexOf(',') >= 0;
        if (legacy)
        {
            if (name is not ("rgb" or "rgba" or "hsl" or "hsla") || inner.IndexOf('/') >= 0) return false;
            foreach (var range in inner.Split(','))
            {
                var part = inner[range].Trim();
                if (part.IsEmpty || part.IndexOfAny(' ', '\t') >= 0) return false;
                args.Add(part.ToString().ToLowerInvariant());
            }
            if (args.Count == 4)
            {
                alpha = args[3];
                args.RemoveAt(3);
            }
            return true;
        }
        int slash = inner.IndexOf('/');
        if (slash >= 0)
        {
            var a = inner[(slash + 1)..].Trim();
            if (a.IsEmpty || a.IndexOfAny(' ', '\t', '/') >= 0) return false;
            alpha = a.ToString().ToLowerInvariant();
            inner = inner[..slash];
        }
        foreach (var range in inner.SplitAny(' ', '\t'))
            if (inner[range] is { IsEmpty: false } part) args.Add(part.ToString().ToLowerInvariant());
        return true;
    }

    /// A number or a percentage; none counts as 0 in the space form. `percent` says which it was.
    private static bool Number(string s, bool legacy, out double v, out bool percent)
    {
        percent = false;
        if (s == "none")
        {
            v = 0;
            return !legacy;
        }
        var span = s.AsSpan();
        if (span.Length > 0 && span[^1] == '%')
        {
            percent = true;
            span = span[..^1];
        }
        return double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    }

    /// A number scaled so 100% is `full` (a plain number taken as it is).
    private static bool Scaled(string s, bool legacy, double full, out double v)
    {
        if (!Number(s, legacy, out v, out bool percent)) return false;
        if (percent) v = v / 100 * full;
        return true;
    }

    /// A hue in degrees: a plain number, or deg, grad, rad or turn.
    private static bool Hue(string s, bool legacy, out double degrees)
    {
        double per = 1;
        var span = s.AsSpan();
        foreach (var (unit, factor) in AngleUnits)
            if (span.EndsWith(unit, StringComparison.Ordinal))
            {
                span = span[..^unit.Length];
                per = factor;
                break;
            }
        if (span.SequenceEqual("none") && per == 1)
        {
            degrees = 0;
            return !legacy;
        }
        if (!double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out degrees) || !double.IsFinite(degrees)) return false;
        degrees *= per;
        return true;
    }

    /// grad before rad: "grad" ends in "rad".
    private static readonly (string unit, double degrees)[] AngleUnits = [("deg", 1), ("grad", 0.9), ("rad", 180 / Math.PI), ("turn", 360)];

    private static Color? Rgb(List<string> a, bool legacy)
    {
        Span<byte> ch = stackalloc byte[3];
        for (int i = 0; i < 3; i++)
        {
            if (!Scaled(a[i], legacy, 255, out double v)) return null;
            ch[i] = (byte)Math.Round(Math.Clamp(v, 0, 255));
        }
        return Color.FromRgb(ch[0], ch[1], ch[2]);
    }

    private static Color? Hsl(List<string> a, bool legacy)
    {
        if (!Hue(a[0], legacy, out double h) || !Scaled(a[1], legacy, 100, out double s) || !Scaled(a[2], legacy, 100, out double l)) return null;
        return ColorBook.FromHsl(h, Math.Clamp(s, 0, 100) / 100, Math.Clamp(l, 0, 100) / 100);
    }

    /// hwb(): the hue at full colour, mixed with white and black; white and black together past 100% are a gray.
    private static Color? Hwb(List<string> a)
    {
        if (!Hue(a[0], false, out double h) || !Scaled(a[1], false, 100, out double w) || !Scaled(a[2], false, 100, out double b)) return null;
        w = Math.Clamp(w, 0, 100) / 100;
        b = Math.Clamp(b, 0, 100) / 100;
        if (w + b >= 1)
        {
            byte g = (byte)Math.Round(w / (w + b) * 255);
            return Color.FromRgb(g, g, g);
        }
        var pure = ColorBook.FromHsl(h, 1, 0.5);
        byte Mix(byte v) => (byte)Math.Round((v / 255.0 * (1 - w - b) + w) * 255);
        return Color.FromRgb(Mix(pure.R), Mix(pure.G), Mix(pure.B));
    }

    /// CIE Lab's a and b at 100%, and LCH's chroma (CSS Color 4).
    private const double LabFull = 125, LchChromaFull = 150;

    /// OKLab's a and b at 100%, and OKLCH's chroma (CSS Color 4).
    private const double OkFull = 0.4;

    private static Color? Lab(List<string> a)
    {
        if (!Scaled(a[0], false, 100, out double l) || !Scaled(a[1], false, LabFull, out double x) || !Scaled(a[2], false, LabFull, out double y)) return null;
        return FromLab(Math.Clamp(l, 0, 100), x, y);
    }

    private static Color? Lch(List<string> a)
    {
        if (!Scaled(a[0], false, 100, out double l) || !Scaled(a[1], false, LchChromaFull, out double c) || !Hue(a[2], false, out double h)) return null;
        double rad = h * Math.PI / 180;
        c = Math.Max(c, 0);
        return FromLab(Math.Clamp(l, 0, 100), c * Math.Cos(rad), c * Math.Sin(rad));
    }

    private static Color? OkLab(List<string> a)
    {
        if (!Scaled(a[0], false, 1, out double l) || !Scaled(a[1], false, OkFull, out double x) || !Scaled(a[2], false, OkFull, out double y)) return null;
        double hue = Math.Atan2(y, x) * 180 / Math.PI;
        return Oklch.Map(Math.Clamp(l, 0, 1), Math.Sqrt(x * x + y * y), hue < 0 ? hue + 360 : hue);
    }

    private static Color? OkLch(List<string> a)
    {
        if (!Scaled(a[0], false, 1, out double l) || !Scaled(a[1], false, OkFull, out double c) || !Hue(a[2], false, out double h)) return null;
        return Oklch.Map(Math.Clamp(l, 0, 1), Math.Max(c, 0), ((h % 360) + 360) % 360);
    }

    /// color(srgb r g b): each channel 0-1 or a percentage.
    private static Color? Srgb(List<string> a)
    {
        Span<byte> ch = stackalloc byte[3];
        for (int i = 0; i < 3; i++)
        {
            if (!Scaled(a[i], false, 1, out double v)) return null;
            ch[i] = (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        }
        return Color.FromRgb(ch[0], ch[1], ch[2]);
    }

    /// CIE Lab (D50, as CSS) to sRGB: XYZ D50, Bradford to D65, linear sRGB, then OKLCH to map it in as CSS does.
    private static Color FromLab(double l, double a, double b)
    {
        const double Kappa = 24389.0 / 27, Epsilon = 216.0 / 24389;
        double fy = (l + 16) / 116, fx = a / 500 + fy, fz = fy - b / 200;
        double xr = fx * fx * fx > Epsilon ? fx * fx * fx : (116 * fx - 16) / Kappa;
        double yr = l > Kappa * Epsilon ? fy * fy * fy : l / Kappa;
        double zr = fz * fz * fz > Epsilon ? fz * fz * fz : (116 * fz - 16) / Kappa;
        double x50 = xr * D50White.x, y50 = yr, z50 = zr * D50White.z;
        double x = 0.955473421488075 * x50 - 0.02309845494876471 * y50 + 0.06325924320057072 * z50;
        double y = -0.0283697093338637 * x50 + 1.0099953980813041 * y50 + 0.021041441191917323 * z50;
        double z = 0.012314014864481998 * x50 - 0.020507649298898964 * y50 + 1.330365926242124 * z50;
        double r = 3.2409699419045226 * x - 1.537383177570094 * y - 0.4986107602930034 * z;
        double g = -0.9692436362808796 * x + 1.8759675015077202 * y + 0.04155505740717559 * z;
        double bl = 0.05563007969699366 * x - 0.20397695888897652 * y + 1.0569715142428786 * z;
        var (ol, oa, ob) = Oklch.LabOfLinear(r, g, bl);
        double hue = Math.Atan2(ob, oa) * 180 / Math.PI;
        return Oklch.Map(ol, Math.Sqrt(oa * oa + ob * ob), hue < 0 ? hue + 360 : hue);
    }

    /// The D50 white CSS Color 4 uses for Lab (X and Z; Y is 1).
    private static readonly (double x, double z) D50White = (0.3457 / 0.3585, (1 - 0.3457 - 0.3585) / 0.3585);
}
