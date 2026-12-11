using System.Windows.Media;

namespace Bloom.Core;

/// A colour's everyday name from its OKLCH lightness, chroma and hue (Oklch): a gray by lightness, a hue word, and a word
/// of its own where people name the region apart from its hue (brown, olive, beige, pink, navy, sky blue), with
/// 짙은 / 연한 / 아주 연한 / 탁한 (dark, light, pale, muted). In OKLCH one lightness looks equally light in every hue, so pure
/// yellow (#FFFF00) is 노랑 and orange (#FFA500) 주황, where HSL's hue bins called them 연두 and 노랑.
internal static class ColorNamer
{
    private enum Hue
    {
        Red,
        Orange,
        Yellow,
        Lime,
        Green,
        Teal,
        SkyBlue,
        Blue,
        Navy,
        Purple,
        Magenta,
        Pink,
        Brown,
        Olive,
        Beige,
    }

    private enum Shade
    {
        None,
        Dark,
        Light,
        Pale,
        Muted,
    }

    /// Under this chroma a colour is a gray; a dark one and a near-white one may hold a little more and still look gray.
    private const double GrayChroma = 0.02, DarkGrayChroma = 0.032, DarkGrayBelow = 0.48, WhiteGrayChroma = 0.025, WhiteGrayAbove = 0.9;

    /// The grays by lightness: black under BlackBelow, white over WhiteAbove, 짙은 회색 and 밝은 회색 past their bounds.
    private const double BlackBelow = 0.22, WhiteAbove = 0.95, DarkGrayLight = 0.42, LightGrayLight = 0.8;

    /// The upper bound of each hue word's range of OKLCH hue, from 0°; past the last one is red again.
    private static readonly (double below, Hue hue)[] Hues =
    [
        (35, Hue.Red), (80, Hue.Orange), (116, Hue.Yellow), (138, Hue.Lime), (170, Hue.Green), (215, Hue.Teal),
        (285, Hue.Blue), (325, Hue.Purple), (350, Hue.Magenta),
    ];

    /// A light magenta short of pink's hues reads as a light purple (violet, plum).
    private const double LightMagentaToPurple = 335, LightMagentaLight = 0.72;

    /// Pink: a red or magenta past PinkLight, or a rose hue (PinkFrom through 0° to PinkTo) past RoseLight with some chroma.
    /// A vivid one (from VividRoseChroma) is pink only up to VividPinkTo: crimson and lipstick reds (#DC143C, #D1495B,
    /// #E53955, 16° to 20°) read as red, where Material's pinks (#E91E63, #FF4081, 2° to 10°) stay pink.
    private const double PinkLight = 0.72, PinkFrom = 345, PinkTo = 20, RoseLight = 0.58, RoseChroma = 0.04, VividRoseChroma = 0.15, VividPinkTo = 14;

    /// Brown: orange to amber hues, not light and not vivid, and a dull red-brown from DullBrownFrom (mahogany, #3E2723;
    /// maroon has more chroma and stays a dark red); light brown (tan) a little lighter and duller.
    private const double BrownFrom = 35, BrownTo = 82, BrownLight = 0.66, BrownChroma = 0.175, DarkBrownLight = 0.36;
    private const double DullBrownFrom = 20, DullBrownChroma = 0.08;
    private const double TanFrom = 55, TanTo = 90, TanLight = 0.85, TanChroma = 0.1;

    /// Beige: a warm near-white with little chroma (cream, wheat).
    private const double BeigeFrom = 55, BeigeTo = 116, BeigeLight = 0.85, BeigeChroma = 0.075;

    /// Olive: yellow and yellow-green hues, not light and not vivid.
    private const double OliveFrom = 82, OliveTo = 138, OliveLight = 0.68, OliveChroma = 0.155, DarkOliveLight = 0.4;

    /// Navy: a dark blue. Sky blue: a light blue or blue-teal.
    private const double NavyFrom = 240, NavyLight = 0.44, SkyFrom = 200, SkyTo = 255, SkyLight = 0.72;

    /// 짙은 under DarkLight (a red under DarkRedLight: maroon, wine); 연한 over LightLight; 아주 연한 over PaleLight with
    /// little chroma; 탁한 under MutedChroma. Yellow to teal are light at full colour (#00FF00 is 0.87), so they are 연한
    /// only past VividLight and under VividChroma.
    private const double DarkLight = 0.4, DarkRedLight = 0.5, LightLight = 0.82, LightPinkLight = 0.84, PaleLight = 0.9, PaleChroma = 0.06, MutedChroma = 0.07;
    private const double VividLight = 0.9, VividChroma = 0.12;

    public static string Of(Color c)
    {
        var (l, ch, h) = Oklch.From(c);
        if (ch < GrayChroma || (ch < DarkGrayChroma && l < DarkGrayBelow) || (ch < WhiteGrayChroma && l > WhiteGrayAbove)) return Gray(l);
        var (shade, hue) = Classify(l, ch, h);
        return Compose(shade, Word(hue));
    }

    private static (Shade, Hue) Classify(double l, double ch, double h)
    {
        var hue = Hue.Red;
        foreach (var (below, word) in Hues)
            if (h < below)
            {
                hue = word;
                break;
            }
        if (hue == Hue.Magenta && h < LightMagentaToPurple && l > LightMagentaLight) hue = Hue.Purple;
        if ((hue is Hue.Red or Hue.Magenta && l > PinkLight) || ((h >= PinkFrom || h < (ch >= VividRoseChroma ? VividPinkTo : PinkTo)) && l > RoseLight && ch > RoseChroma))
            return (l > PaleLight && ch < PaleChroma ? Shade.Pale : l > LightPinkLight ? Shade.Light : ch < MutedChroma ? Shade.Muted : Shade.None, Hue.Pink);
        if ((h >= BrownFrom || (h >= DullBrownFrom && ch < DullBrownChroma)) && h < BrownTo && l < BrownLight && ch < BrownChroma) return (l < DarkBrownLight ? Shade.Dark : Shade.None, Hue.Brown);
        if (h >= BeigeFrom && h < BeigeTo && l >= BeigeLight && ch < BeigeChroma) return (Shade.None, Hue.Beige);
        if (h >= TanFrom && h < TanTo && l >= BrownLight && l < TanLight && ch < TanChroma) return (Shade.Light, Hue.Brown);
        if (h >= OliveFrom && h < OliveTo && l < OliveLight && ch < OliveChroma) return (l < DarkOliveLight ? Shade.Dark : Shade.None, Hue.Olive);
        if (hue == Hue.Blue && h >= NavyFrom && l < NavyLight) return (Shade.None, Hue.Navy);
        if (h >= SkyFrom && h < SkyTo && l > SkyLight) return (l > PaleLight && ch < PaleChroma ? Shade.Pale : Shade.None, Hue.SkyBlue);
        if (l < (hue == Hue.Red ? DarkRedLight : DarkLight)) return (Shade.Dark, hue);
        if (hue is Hue.Yellow or Hue.Lime or Hue.Green or Hue.Teal)
            return (l > VividLight && ch < VividChroma ? Shade.Light : ch < MutedChroma ? Shade.Muted : Shade.None, hue);
        if (l > LightLight) return (ch < PaleChroma ? Shade.Pale : Shade.Light, hue);
        return (ch < MutedChroma ? Shade.Muted : Shade.None, hue);
    }

    private static string Gray(double l) =>
        l < BlackBelow ? Tr("검정", "Black")
        : l > WhiteAbove ? Tr("흰색", "White")
        : l < DarkGrayLight ? Tr("짙은 회색", "Dark Gray")
        : l > LightGrayLight ? Tr("밝은 회색", "Light Gray")
        : Tr("회색", "Gray");

    private static string Word(Hue hue) => hue switch
    {
        Hue.Red => Tr("빨강", "Red"),
        Hue.Orange => Tr("주황", "Orange"),
        Hue.Yellow => Tr("노랑", "Yellow"),
        Hue.Lime => Tr("연두", "Lime"),
        Hue.Green => Tr("초록", "Green"),
        Hue.Teal => Tr("청록", "Teal"),
        Hue.SkyBlue => Tr("하늘색", "Sky Blue"),
        Hue.Blue => Tr("파랑", "Blue"),
        Hue.Navy => Tr("남색", "Navy"),
        Hue.Purple => Tr("보라", "Purple"),
        Hue.Magenta => Tr("자주", "Magenta"),
        Hue.Pink => Tr("분홍", "Pink"),
        Hue.Brown => Tr("갈색", "Brown"),
        Hue.Olive => Tr("올리브", "Olive"),
        _ => Tr("베이지", "Beige"),
    };

    private static string Compose(Shade shade, string word) => shade switch
    {
        Shade.Dark => Tr($"짙은 {word}", $"Dark {word}"),
        Shade.Light => Tr($"연한 {word}", $"Light {word}"),
        Shade.Pale => Tr($"아주 연한 {word}", $"Pale {word}"),
        Shade.Muted => Tr($"탁한 {word}", $"Muted {word}"),
        _ => word,
    };
}
