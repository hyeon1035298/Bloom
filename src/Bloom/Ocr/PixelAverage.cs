using System;
using System.Windows.Media;

namespace Bloom.Ocr;

/// The mean colour of a block of screen pixels, taken in linear light: averaging the sRGB bytes themselves darkens a
/// mix (black and white half and half would come out #808080, but light gives #BCBCBC).
internal static class PixelAverage
{
    private const double DecodeKnee = 0.04045, EncodeKnee = 0.0031308, Slope = 12.92, Scale = 1.055, Offset = 0.055, Gamma = 2.4;

    /// each sRGB byte's linear value, so a read costs a lookup and not a Math.Pow
    private static readonly double[] Linear = BuildLinear();

    private static double[] BuildLinear()
    {
        var table = new double[256];
        for (int i = 0; i < table.Length; i++)
        {
            double s = i / 255.0;
            table[i] = s <= DecodeKnee ? s / Slope : Math.Pow((s + Offset) / Scale, Gamma);
        }
        return table;
    }

    /// The mean of the first `count` pixels of `bgra` (4 bytes each: B, G, R, then alpha, which is not read).
    public static Color Of(byte[] bgra, int count)
    {
        double b = 0, g = 0, r = 0;
        for (int i = 0, o = 0; i < count; i++, o += 4)
        {
            b += Linear[bgra[o]];
            g += Linear[bgra[o + 1]];
            r += Linear[bgra[o + 2]];
        }
        return Color.FromRgb(Encode(r / count), Encode(g / count), Encode(b / count));
    }

    private static byte Encode(double linear)
    {
        double s = linear <= EncodeKnee ? linear * Slope : Scale * Math.Pow(linear, 1 / Gamma) - Offset;
        return (byte)Math.Clamp(Math.Round(s * 255), 0, 255);
    }
}
