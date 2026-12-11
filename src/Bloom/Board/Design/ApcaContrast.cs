using System;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Board.Design;

/// Polarity of a foreground/background contrast pair in APCA.
internal enum ApcaPolarity
{
    None,
    BlackOnWhite,
    WhiteOnBlack,
}

/// Readability tier classified by absolute APCA Lc magnitude.
internal enum ApcaTier
{
    Low,
    NonText,
    Large,
    Normal,
    Body,
}

/// Complete APCA-W3 evaluation for a foreground/background pair.
internal readonly record struct ApcaResult(double Lc, double AbsLc, ApcaPolarity Polarity, ApcaTier Tier);

/// Pure C# APCA-W3 0.0.98G-4g perceptual contrast (Lc in roughly -108 to +106).
/// Positive Lc indicates dark text on a lighter background (BoW); negative Lc indicates light text on a darker background (WoB).
internal static class ApcaContrast
{
    public const double BodyMin = 90.0;
    public const double NormalMin = 75.0;
    public const double LargeMin = 60.0;
    public const double NonTextMin = 45.0;

    // Official APCA-W3 0.0.98G-4g constants.
    private const double MainTrc = 2.4;
    private const double SRco = 0.2126729;
    private const double SGco = 0.7151522;
    private const double SBco = 0.0721750;
    private const double BlkThrs = 0.022;
    private const double BlkClmp = 1.414;
    private const double DeltaYMin = 0.0005;
    private const double NormBg = 0.56;
    private const double NormTxt = 0.57;
    private const double RevBg = 0.65;
    private const double RevTxt = 0.62;
    private const double ScaleBow = 1.14;
    private const double ScaleWob = 1.14;
    private const double LoBowOffset = 0.027;
    private const double LoWobOffset = 0.027;
    private const double LoClip = 0.1;

    private static readonly double[] Pow24 = MakePow24();

    /// Computes signed APCA Lc (roughly -108 to +106). Translucent foregrounds are alpha-composited over `background`.
    public static double ComputeLc(Color text, Color background)
    {
        var fg = text.A < 255 ? ColorPair.Over(text, background) : text;
        double txtY = SoftClamp(ScreenLuminance(fg));
        double bgY = SoftClamp(ScreenLuminance(background));

        if (Math.Abs(bgY - txtY) < DeltaYMin) return 0.0;

        if (bgY > txtY)
        {
            double sapc = (Math.Pow(bgY, NormBg) - Math.Pow(txtY, NormTxt)) * ScaleBow;
            double output = sapc < LoClip ? 0.0 : sapc - LoBowOffset;
            return output * 100.0;
        }
        else
        {
            double sapc = (Math.Pow(bgY, RevBg) - Math.Pow(txtY, RevTxt)) * ScaleWob;
            double output = sapc > -LoClip ? 0.0 : sapc + LoWobOffset;
            return output * 100.0;
        }
    }

    /// Evaluates signed Lc, magnitude, polarity and readability tier together.
    public static ApcaResult Evaluate(Color text, Color background)
    {
        double lc = ComputeLc(text, background);
        double absLc = Math.Abs(lc);
        return new ApcaResult(lc, absLc, PolarityOf(lc), TierOf(lc));
    }

    public static ApcaPolarity PolarityOf(double lc) => lc > 0.0 ? ApcaPolarity.BlackOnWhite : lc < 0.0 ? ApcaPolarity.WhiteOnBlack : ApcaPolarity.None;

    public static ApcaTier TierOf(double lc)
    {
        double abs = Math.Abs(lc);
        if (abs >= BodyMin) return ApcaTier.Body;
        if (abs >= NormalMin) return ApcaTier.Normal;
        if (abs >= LargeMin) return ApcaTier.Large;
        if (abs >= NonTextMin) return ApcaTier.NonText;
        return ApcaTier.Low;
    }

    /// APCA screen luminance Y using pure 2.4 gamma TRC per 0.0.98G-4g.
    public static double ScreenLuminance(Color color) => SRco * Pow24[color.R] + SGco * Pow24[color.G] + SBco * Pow24[color.B];

    private static double SoftClamp(double y) => y > BlkThrs ? y : y + Math.Pow(BlkThrs - y, BlkClmp);

    private static double[] MakePow24()
    {
        var table = new double[256];
        for (int i = 0; i < 256; i++) table[i] = Math.Pow(i / 255.0, MainTrc);
        return table;
    }
}
