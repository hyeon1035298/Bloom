using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace Bloom.Core;

/// The colour text Bloom puts on the clipboard for the user, in the HEX style set in 설정 > 도구 > 컬러 피커
/// (Settings.ColorHexStyle): upper case with # (#E05A8A), lower case (#e05a8a) or without # (E05A8A). CSS keeps its #
/// (it needs one) and follows only the case. What Bloom stores and shows stays ColorBook.Hex's upper case with #.
internal static class ColorCodes
{
    /// Settings.ColorHexStyle's values; any other reads as HexUpper.
    public const string HexUpper = "upper", HexLower = "lower", HexBare = "bare";

    /// Settings.ColorAfterPick's values: the colour view opens on the picked colour (any other value reads so), or its
    /// HEX is copied and the launcher stays closed.
    public const string OpenAfterPick = "open", CopyAfterPick = "copy";

    /// Decimals of oklch(): lightness and chroma to 4, hue to 2. Read back through OKLab, 99.9% of all sRGB colours
    /// land on the same bytes and none is more than one step off; with 3 and 1 a fifth of them move, some by 9 steps.
    private const string OklchLightness = "0.####", OklchChroma = "0.####", OklchHue = "0.##";

    /// The style set now.
    public static string Style => StyleOf(Settings.Current.ColorHexStyle);

    /// A Settings.ColorHexStyle value as a style (an unknown one reads as HexUpper).
    public static string StyleOf(string? value) => value is HexLower or HexBare ? value : HexUpper;

    /// Whether the picked colour is copied without opening the colour view.
    public static bool CopiesAfterPick => Settings.Current.ColorAfterPick == CopyAfterPick;

    public static string Hex(Color c) => Hex(c, Style);

    /// ColorCss.Hex's text (#RRGGBBAA when the colour is see-through) in `style`.
    public static string Hex(Color c, string style) => style switch
    {
        HexLower => ColorCss.Hex(c).ToLowerInvariant(),
        HexBare => ColorCss.Hex(c)[1..],
        _ => ColorCss.Hex(c),
    };

    /// The colours one a line (a palette's HEX 목록).
    public static string HexList(IEnumerable<Color> colors) => string.Join("\n", colors.Select(c => Hex(c)));

    /// A gradient's 색 코드만 복사: its colours joined by ", ".
    public static string Codes(IEnumerable<Color> colors) => string.Join(", ", colors.Select(c => Hex(c)));

    /// CSS's own text (ColorBook.Css's gradient, CssVariables) in the style's case: CSS names and units are lower case
    /// already, so lowering the whole text only lowers the HEX digits; the # stays.
    public static string Css(string css) => Style == HexLower ? css.ToLowerInvariant() : css;

    public static string Css(IReadOnlyList<Color> stops) => Css(ColorBook.Css(stops));

    public static string CssVariables(IEnumerable<Color> colors) => Css(ColorBook.CssVariables(colors));

    /// CSS Color 4's space-separated rgb(): "rgb(224 90 138)".
    public static string RgbModern(Color c) => $"rgb({c.R} {c.G} {c.B}{ColorBook.AlphaTail(c, " / ")})";

    /// CSS Color 4's oklch(): "oklch(0.6522 0.1711 2.41)". A grey (chroma rounding to 0) has hue 0.
    public static string Oklch(Color c)
    {
        var (l, ch, h) = Core.Oklch.From(c);
        string chroma = ch.ToString(OklchChroma, CultureInfo.InvariantCulture);
        string hue = chroma == "0" ? "0" : (Math.Round(h, 2) % 360).ToString(OklchHue, CultureInfo.InvariantCulture);
        return $"oklch({l.ToString(OklchLightness, CultureInfo.InvariantCulture)} {chroma} {hue}{ColorBook.AlphaTail(c, " / ")})";
    }
}
