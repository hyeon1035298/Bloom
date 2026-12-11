using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Bloom.Core;

/// OKLab and OKLCH (Björn Ottosson's space): lightness (0-1), chroma (0 up to about 0.37) and hue (0-360) where equal
/// steps look equal. A colour darkened here keeps the hue it is seen as (in HSL a red darkened turns toward orange), and
/// one lightness looks equally light in every hue (in HSL a yellow and a blue of one lightness are far apart).
internal static class Oklch
{
    /// About the smallest difference anyone sees, as an OKLab distance; CSS Color 4 maps colours into sRGB within it.
    public const double JustNoticeable = 0.02;

    public static (double l, double c, double h) From(Color color)
    {
        var (lightness, a, b) = Lab(color);
        double hue = Math.Atan2(b, a) * 180 / Math.PI;
        return (lightness, Math.Sqrt(a * a + b * b), hue < 0 ? hue + 360 : hue);
    }

    public static (double l, double a, double b) Lab(Color c) => Lab(c.R, c.G, c.B);

    /// sRGB channels (0-255; a fraction too, e.g. the mean of many pixels) in OKLab.
    public static (double l, double a, double b) Lab(double r, double g, double b) => LabOfLinear(Linear(r), Linear(g), Linear(b));

    /// How far apart two colours look (straight-line OKLab): JustNoticeable is a just-visible step, black to white is 1.
    public static double Distance(Color x, Color y)
    {
        var (l1, a1, b1) = Lab(x);
        var (l2, a2, b2) = Lab(y);
        return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
    }

    /// How far a colour is from a gradient (OKLab): its distance to the nearest point of the straight lines between the
    /// gradient's neighbouring colours, so a colour midway along one is as near as one at an end.
    public static double ToPath(Color c, IReadOnlyList<Color> stops)
    {
        var p = Lab(c);
        if (stops.Count == 1) return Distance(c, stops[0]);
        double nearest = double.MaxValue;
        for (int i = 0; i + 1 < stops.Count; i++) nearest = Math.Min(nearest, ToSegment(p, Lab(stops[i]), Lab(stops[i + 1])));
        return nearest;
    }

    private static double ToSegment((double l, double a, double b) p, (double l, double a, double b) s, (double l, double a, double b) e)
    {
        double dl = e.l - s.l, da = e.a - s.a, db = e.b - s.b, len2 = dl * dl + da * da + db * db;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.l - s.l) * dl + (p.a - s.a) * da + (p.b - s.b) * db) / len2, 0, 1);
        double x = p.l - (s.l + t * dl), y = p.a - (s.a + t * da), z = p.b - (s.b + t * db);
        return Math.Sqrt(x * x + y * y + z * z);
    }

    /// The sRGB colour at (l, c, h). Where that chroma is past what sRGB can show at this lightness, the most chroma it
    /// can show (hue and lightness kept), found by halving.
    public static Color To(double l, double c, double h)
    {
        if (Fits(l, c, h, out var rgb)) return Bytes(rgb);
        double lo = 0, hi = c;
        for (int i = 0; i < GamutSteps; i++)
        {
            double mid = (lo + hi) / 2;
            if (Fits(l, mid, h, out _)) lo = mid;
            else hi = mid;
        }
        Fits(l, lo, h, out rgb);
        return Bytes(rgb);
    }

    /// The sRGB colour at (l, c, h) mapped in the way CSS Color 4 does: lightness and hue kept and the chroma lowered,
    /// but only until clipping to sRGB changes the colour by less than JustNoticeable. A colour just past the edge so
    /// keeps more of its chroma than To gives it, and a browser drawing the same OKLCH colour shows the same one.
    public static Color Map(double l, double c, double h)
    {
        if (l >= 1) return Color.FromRgb(255, 255, 255);
        if (l <= 0) return Color.FromRgb(0, 0, 0);
        if (Fits(l, c, h, out var rgb)) return Bytes(rgb);
        if (ClipGap(l, c, h, rgb) < JustNoticeable) return Bytes(rgb);
        double lo = 0, hi = c;
        bool loFits = true;
        while (hi - lo > MapEpsilon)
        {
            double mid = (lo + hi) / 2;
            bool fits = Fits(l, mid, h, out rgb);
            if (loFits && fits)
            {
                lo = mid;
                continue;
            }
            double gap = ClipGap(l, mid, h, rgb);
            if (gap >= JustNoticeable) hi = mid;
            else
            {
                if (JustNoticeable - gap < MapEpsilon) return Bytes(rgb);
                loFits = false;
                lo = mid;
            }
        }
        Fits(l, lo, h, out rgb);
        return Bytes(rgb);
    }

    /// Halvings of the chroma when a colour is out of sRGB: 2^-20 of it, far under one step of a byte.
    private const int GamutSteps = 20;

    /// CSS Color 4's ε for its chroma search.
    private const double MapEpsilon = 1e-4;

    /// How far past 0 or 1 a linear channel may be and still count as in sRGB (rounding of the matrices).
    private const double GamutSlack = 1e-6;

    private static bool Fits(double l, double c, double h, out (double r, double g, double b) rgb)
    {
        double rad = h * Math.PI / 180, a = c * Math.Cos(rad), b = c * Math.Sin(rad);
        double l3 = Cube(l + 0.3963377774 * a + 0.2158037573 * b);
        double m3 = Cube(l - 0.1055613458 * a - 0.0638541728 * b);
        double s3 = Cube(l - 0.0894841775 * a - 1.2914855480 * b);
        rgb = (4.0767416621 * l3 - 3.3077115913 * m3 + 0.2309699292 * s3,
            -1.2684380046 * l3 + 2.6097574011 * m3 - 0.3413193965 * s3,
            -0.0041960863 * l3 - 0.7034186147 * m3 + 1.7076147010 * s3);
        return In(rgb.r) && In(rgb.g) && In(rgb.b);
        static bool In(double v) => v >= -GamutSlack && v <= 1 + GamutSlack;
        static double Cube(double v) => v * v * v;
    }

    /// How far (OKLab) the colour (l, c, h), whose linear channels are `rgb`, moves when those are clipped to 0-1.
    private static double ClipGap(double l, double c, double h, (double r, double g, double b) rgb)
    {
        var (l2, a2, b2) = LabOfLinear(Math.Clamp(rgb.r, 0, 1), Math.Clamp(rgb.g, 0, 1), Math.Clamp(rgb.b, 0, 1));
        double rad = h * Math.PI / 180, a = c * Math.Cos(rad), b = c * Math.Sin(rad);
        return Math.Sqrt((l - l2) * (l - l2) + (a - a2) * (a - a2) + (b - b2) * (b - b2));
    }

    /// Linear-light sRGB channels (0-1, or past them for a colour sRGB cannot show) in OKLab.
    public static (double l, double a, double b) LabOfLinear(double r, double g, double b)
    {
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    private static Color Bytes((double r, double g, double b) rgb) => Color.FromRgb(Byte(rgb.r), Byte(rgb.g), Byte(rgb.b));

    private static double Linear(double v)
    {
        double x = v / 255.0;
        return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static byte Byte(double linear)
    {
        double x = Math.Clamp(linear, 0, 1);
        double v = x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
        return (byte)Math.Round(v * 255);
    }
}
