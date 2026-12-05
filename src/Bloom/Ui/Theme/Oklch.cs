using System;
using System.Windows.Media;

namespace Bloom.Ui;

/// OKLCH: lightness (0-1), chroma (0 up to about 0.37) and hue (0-360) in a space where equal steps look equal. A colour
/// darkened here keeps the hue it is seen as; in HSL a red darkened turns toward orange.
internal static class Oklch
{
    public static (double l, double c, double h) From(Color color)
    {
        double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        double lightness = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        double a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
        double bb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
        double hue = Math.Atan2(bb, a) * 180 / Math.PI;
        return (lightness, Math.Sqrt(a * a + bb * bb), hue < 0 ? hue + 360 : hue);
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

    /// Halvings of the chroma when a colour is out of sRGB: 2^-20 of it, far under one step of a byte.
    private const int GamutSteps = 20;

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

    private static Color Bytes((double r, double g, double b) rgb) => Color.FromRgb(Byte(rgb.r), Byte(rgb.g), Byte(rgb.b));

    private static double Linear(byte v)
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
