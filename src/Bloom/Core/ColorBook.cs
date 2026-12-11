using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Bloom.Core;

/// The colours picked from the screen (or typed), newest first (colors.json, 24 kept), and the palettes made from
/// pictures (컬러 팔레트, PalettesKept kept).
internal sealed partial class ColorBook
{
    public List<string> Recent { get; set; } = new();
    public List<SavedPalette> Palettes { get; set; } = new();

    public const int PalettesKept = 12;

    [JsonIgnore] private static Saver? saver;
    [JsonIgnore] public static ColorBook Current { get; private set; } = new();

    public static void Load()
    {
        saver?.Dispose();
        Current = Json.Load<ColorBook>(Paths.In("colors.json")).Cleaned();
        saver = Saver.ForJson(Paths.In("colors.json"), () => Current);
    }

    /// What colors.json gave made safe to show: a list it gave as null is empty; a colour that doesn't read, and a
    /// palette that is null or keeps no colour, are left out; each list stays within what is kept.
    public ColorBook Cleaned()
    {
        Recent = (Recent ?? new()).Where(h => h is not null && Parse(h) is not null).Take(24).ToList();
        Palettes = (Palettes ?? new()).Where(p => p is not null && p.Clean()).Take(PalettesKept).ToList();
        return this;
    }

    /// The colour the colour view is about (the newest one).
    public static Color? Now => Current.Recent.Count > 0 && Parse(Current.Recent[0]) is { } c ? c : null;

    public static void Add(Color c)
    {
        string hex = Hex(c);
        Current.Recent.RemoveAll(h => string.Equals(h, hex, StringComparison.OrdinalIgnoreCase));
        Current.Recent.Insert(0, hex);
        if (Current.Recent.Count > 24) Current.Recent.RemoveRange(24, Current.Recent.Count - 24);
        saver?.Touch();
    }

    /// A palette made, or made again with another count: first in the list, in place of the one made before from the
    /// same picture; the oldest past PalettesKept go.
    public static void AddPalette(SavedPalette p)
    {
        Current.Palettes.RemoveAll(x => ReferenceEquals(x, p) || (p.Source is not null && string.Equals(x.Source, p.Source, StringComparison.OrdinalIgnoreCase)));
        Current.Palettes.Insert(0, p);
        if (Current.Palettes.Count > PalettesKept) Current.Palettes.RemoveRange(PalettesKept, Current.Palettes.Count - PalettesKept);
        saver?.Touch();
    }

    public static void Clear()
    {
        Current.Recent.Clear();
        Current.Palettes.Clear();
        saver?.Touch();
    }

    public static void Flush() => saver?.Flush();

    // ── text ────────────────────────────────────────────────────────────────────────────────────
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static string Rgb(Color c) => $"rgb({c.R}, {c.G}, {c.B})";

    public static string Hsl(Color c)
    {
        var (h, s, l) = ToHsl(c);
        return $"hsl({Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)";
    }

    /// A palette's 전체 복사: the HEX codes one a line, or CSS custom properties numbered from 1 (--color-1: #RRGGBB;).
    public static string HexList(IEnumerable<Color> colors) => string.Join("\n", colors.Select(Hex));

    public static string CssVariables(IEnumerable<Color> colors) => string.Join("\n", colors.Select((c, i) => $"--color-{i + 1}: {Hex(c)};"));

    [GeneratedRegex(@"^#?([0-9a-f]{3}|[0-9a-f]{6})$", RegexOptions.IgnoreCase)]
    private static partial Regex HexForm();

    [GeneratedRegex(@"^rgba?\(\s*(\d{1,3})\s*[, ]\s*(\d{1,3})\s*[, ]\s*(\d{1,3})\s*(?:[,/]\s*[\d.]+%?\s*)?\)$", RegexOptions.IgnoreCase)]
    private static partial Regex RgbForm();

    [GeneratedRegex(@"^hsla?\(\s*(\d{1,3}(?:\.\d+)?)(?:deg)?\s*[, ]\s*(\d{1,3}(?:\.\d+)?)%\s*[, ]\s*(\d{1,3}(?:\.\d+)?)%\s*(?:[,/]\s*[\d.]+%?\s*)?\)$", RegexOptions.IgnoreCase)]
    private static partial Regex HslForm();

    /// "#ff5a8a", "ff5a8a" (only with a # or a letter in it, so a number stays a number), "#f5a", "rgb(255, 90, 138)", "hsl(342, 100%, 68%)".
    public static Color? Parse(string text)
    {
        string t = text.Trim();
        if (HexForm().Match(t) is { Success: true } h)
        {
            string v = h.Groups[1].Value;
            if (!t.StartsWith('#') && (v.Length == 3 || v.All(char.IsDigit))) return null;
            if (v.Length == 3) v = string.Concat(v.Select(ch => $"{ch}{ch}"));
            return Color.FromRgb(Byte(v, 0), Byte(v, 2), Byte(v, 4));
        }
        if (RgbForm().Match(t) is { Success: true } r)
        {
            int R = int.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture), G = int.Parse(r.Groups[2].Value, CultureInfo.InvariantCulture), B = int.Parse(r.Groups[3].Value, CultureInfo.InvariantCulture);
            return R > 255 || G > 255 || B > 255 ? null : Color.FromRgb((byte)R, (byte)G, (byte)B);
        }
        if (HslForm().Match(t) is { Success: true } s)
        {
            double H = double.Parse(s.Groups[1].Value, CultureInfo.InvariantCulture), S = double.Parse(s.Groups[2].Value, CultureInfo.InvariantCulture), L = double.Parse(s.Groups[3].Value, CultureInfo.InvariantCulture);
            return S > 100 || L > 100 ? null : FromHsl(H, S / 100, L / 100);
        }
        return null;
    }

    private static byte Byte(string hex, int at) => byte.Parse(hex.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    // ── maths ───────────────────────────────────────────────────────────────────────────────────
    public static (double h, double s, double l) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    public static Color FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360 / 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        if (s < 1e-9)
        {
            byte v = (byte)Math.Round(l * 255);
            return Color.FromRgb(v, v, v);
        }
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        static double Part(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        }
        return Color.FromRgb((byte)Math.Round(Part(p, q, h + 1 / 3.0) * 255), (byte)Math.Round(Part(p, q, h) * 255), (byte)Math.Round(Part(p, q, h - 1 / 3.0) * 255));
    }

    /// WCAG relative luminance and contrast ratio (for "흰 글자 4.6:1").
    public static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// The nearest everyday colour name ("분홍", "남색" …) for the subtitle.
    public static string Name(Color c)
    {
        var (h, s, l) = ToHsl(c);
        if (l < 0.1) return Tr("검정", "Black");
        if (l > 0.94) return Tr("흰색", "White");
        if (s < 0.1) return l < 0.35 ? Tr("짙은 회색", "Dark Gray") : l > 0.7 ? Tr("밝은 회색", "Light Gray") : Tr("회색", "Gray");
        string hue = h switch
        {
            < 12 or >= 345 => Tr("빨강", "Red"),
            < 35 => l < 0.4 ? Tr("갈색", "Brown") : Tr("주황", "Orange"),
            < 55 => Tr("노랑", "Yellow"),
            < 75 => Tr("연두", "Lime"),
            < 160 => Tr("초록", "Green"),
            < 190 => Tr("청록", "Teal"),
            < 205 => Tr("하늘", "Sky"),
            < 250 => Tr("파랑", "Blue"),
            < 275 => Tr("남보라", "Indigo"),
            < 300 => Tr("보라", "Purple"),
            < 330 => Tr("자주", "Magenta"),
            _ => Tr("분홍", "Pink"),
        };
        if (h is >= 330 and < 345 || (hue == Tr("빨강", "Red") && l > 0.7)) hue = Tr("분홍", "Pink");
        return l < 0.28 ? Tr($"짙은 {hue}", $"Dark {hue}") : l > 0.78 ? Tr($"연한 {hue}", $"Light {hue}") : hue;
    }

    // ── gradients ───────────────────────────────────────────────────────────────────────────────
    /// The gradient as CSS's plain linear-gradient, mixed in sRGB as Brush draws it.
    public static string Css(IReadOnlyList<Color> stops, int angle = 135)
    {
        var parts = stops.Select((c, i) => $"{Hex(c)} {Math.Round(100.0 * i / Math.Max(1, stops.Count - 1))}%");
        return $"linear-gradient({angle}deg, {string.Join(", ", parts)})";
    }

    /// The gradient through `stops`, evenly spaced, mixed in sRGB: the way CSS draws it by default and design tools do
    /// with the same colours, so what is copied looks the same wherever it goes, uiGradients' as their authors made them.
    /// The colours themselves are chosen in OKLCH (Suggest).
    public static LinearGradientBrush Brush(IReadOnlyList<Color> stops)
    {
        var b = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(1, 1) };
        for (int i = 0; i < stops.Count; i++) b.GradientStops.Add(new GradientStop(stops[i], (double)i / Math.Max(1, stops.Count - 1)));
        b.Freeze();
        return b;
    }

    /// A palette as even stripes, left to right, with hard edges (its row's swatch).
    public static LinearGradientBrush Stripes(IReadOnlyList<Color> colors)
    {
        var b = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0.5), EndPoint = new System.Windows.Point(1, 0.5) };
        for (int i = 0; i < colors.Count; i++)
        {
            b.GradientStops.Add(new GradientStop(colors[i], (double)i / colors.Count));
            b.GradientStops.Add(new GradientStop(colors[i], (double)(i + 1) / colors.Count));
        }
        b.Freeze();
        return b;
    }

    /// Gradients made from one colour: its neighbours, lighter and deeper, its opposite, toward sunset or sea, pastel.
    /// Made in OKLCH, where one lightness looks equally light in every hue: a colour's partners (its neighbours, its
    /// opposite, the triad) keep its lightness and chroma and only turn, so none looks brighter or duller than it does
    /// in HSL (where a yellow's opposite blue is far darker), except where a yellow would look olive (Lift); what sRGB
    /// cannot show is brought in as CSS does, after moving toward a lightness where most of it shows (Oklch.Holding).
    public static List<(string name, string about, Color[] stops)> Suggest(Color c)
    {
        var (l, chroma, h) = Oklch.From(c);
        var list = new List<(string, string, Color[])>();
        if (chroma < GrayChroma)
        {
            // a gray: tones of itself, plus a cool and a warm tint
            list.Add((Tr("명암", "Monochrome"), Tr("같은 회색의 밝고 어두운 쪽", "Lighter and darker shades of the same gray"), new[] { Oklch.Map(Math.Min(l + ToneStep, 0.96), 0, 0), Oklch.Map(Math.Max(l - ToneStep, 0.12), 0, 0) }));
            // a tint keeps its chroma visible: black and white show none, so theirs moves just far enough off them
            list.Add((Tr("차가운 회색", "Cool Gray"), Tr("푸른 기운을 조금", "With a subtle blue tint"), new[] { c, Tinted(l, CoolHue) }));
            list.Add((Tr("따뜻한 회색", "Warm Gray"), Tr("붉은 기운을 조금", "With a subtle warm tint"), new[] { c, Tinted(l, WarmHue) }));
            list.Add((Tr("먹물", "Ink"), Tr("검정으로 가라앉기", "Fading into deep black"), new[] { c, Inked(l) }));
            return list;
        }
        double pc = Math.Max(chroma, PartnerChroma);
        // a partner keeps the colour's lightness (held between PartnerFloor and PartnerCeiling), lifted out of olive
        // (Lift), and moved toward its hue's cusp where sRGB would show it almost white (a yellow's opposite blue-violet
        // keeps PartnerKeep of the chroma)
        double lp = Math.Clamp(l, PartnerFloor, PartnerCeiling);
        Color Turned(double hue) => Oklch.Map(Oklch.Holding(lp + Lift(l, chroma, h, hue) * Math.Max(0, MurkyLight - lp), pc * PartnerKeep, hue), pc, hue);
        list.Add((Tr("같은 계열", "Analogous"), Tr("색상환 이웃 사이 (±25°)", "Adjacent on the color wheel (±25°)"), new[] { Turned(h - 25), Turned(h + 25) }));
        list.Add((Tr("밝게 → 이 색", "Light → This Color"), Tr("같은 색의 밝은 쪽에서", "From a lighter tint of this color"), new[] { Oklch.Map(l + Math.Min(ToneStep, (1 - l) * TintReach), chroma * 0.7, h), c }));
        list.Add((Tr("이 색 → 깊게", "This Color → Deep"), Tr("같은 색의 어두운 쪽으로", "To a deeper shade of this color"), new[] { c, Oklch.Map(l - Math.Min(ToneStep, l * ShadeReach), pc, Deepened(h)) }));
        list.Add((Tr("보색 대비", "Complementary"), Tr("색상환 반대편 (180°)", "Opposite on the color wheel (180°)"), new[] { c, Turned(h + Opposite) }));
        list.Add((Tr("세 색 조화", "Triadic"), Tr("120°씩 떨어진 세 색", "Three colors spaced 120° apart"), new[] { Turned(h - 120), c, Turned(h + 120) }));
        list.Add((Tr("노을 쪽으로", "Toward Sunset"), Tr("주황 · 분홍빛으로 번지게", "Blending into orange and pink"), new[] { c, Toward(l, pc, h, (0.72, 0.15, SunsetHue), PinkHue) }));
        list.Add((Tr("바다 쪽으로", "Toward Ocean"), Tr("청록 · 파랑으로 번지게", "Blending into teal and blue"), new[] { c, Toward(l, pc, h, (0.62, 0.11, OceanHue), TealHue) }));
        list.Add((Tr("파스텔", "Pastel"), Tr("연하고 부드럽게", "Soft and gentle tones"), new[] { Oklch.Map(0.88, 0.07, h), Oklch.Map(0.87, 0.07, h + 40) }));
        return list;
    }

    /// Under this OKLCH chroma a colour is a gray (a tinted gray included): its suggestions are tones and tints.
    private const double GrayChroma = 0.025;

    /// The least chroma of a colour's partners, so a muted colour still gets partners that read as colours.
    private const double PartnerChroma = 0.06;

    /// How much lighter or darker the tint, the shade and a gray's tones are (OKLCH lightness).
    private const double ToneStep = 0.2;

    /// Near white or black a ToneStep would pass them: the tint goes at most TintReach of the way to white and the
    /// shade at most ShadeReach of the way to black, so the tint stays lighter than the colour and the shade darker.
    private const double TintReach = 0.8, ShadeReach = 0.5;

    /// The share of a partner's chroma kept where sRGB cannot show it at the colour's lightness (Oklch.Holding).
    private const double PartnerKeep = 0.5;

    /// A gray's tints: a little chroma toward blue or toward warm.
    private const double TintChroma = 0.03, CoolHue = 250, WarmHue = 60;

    private static Color Tinted(double l, double hue) => Oklch.Map(Oklch.Holding(Math.Clamp(l, PartnerFloor, PartnerCeiling), TintChroma, hue), TintChroma, hue);

    /// The lightness a partner (and a gray's tint) is held between. A hue shows little near black and white: a
    /// near-black colour's partners at its own lightness look black too, and a near-white one's look white on white,
    /// so theirs stay at least PartnerFloor and at most PartnerCeiling, where their hue reads.
    private const double PartnerFloor = 0.45, PartnerCeiling = 0.85;

    /// Where a gray's ink ends: a blue-black at InkLight, or half the gray's lightness for a gray darker than twice that,
    /// so it ends deeper than the gray; never under InkFloor, the darkest at which its blue still shows in whole bytes,
    /// so a gray darker than that (black) still ends in another colour, if a little lighter.
    private const double InkLight = 0.18, InkChroma = 0.015, InkHue = 280, InkFloor = 0.1;

    private static Color Inked(double l) => Oklch.Map(Math.Max(InkFloor, Math.Min(InkLight, l / 2)), InkChroma, InkHue);

    /// Hues from amber to yellow-green look brown or olive under MurkyLight, though as light as the colour: a partner
    /// turned into them (a pink's triad, a blue's opposite) is lifted toward MurkyLight, where they look yellow and amber.
    /// Every part of the lift fades in rather than switching, so two colours a step apart get partners a step apart,
    /// never one dark and one light:
    /// - the partner's hue: across MurkyEdge° on each side of each end of the band;
    /// - the colour's own distance from the band: a colour of those hues gets none (an olive's neighbours stay olive),
    ///   a far partner (the opposite, the triad, which start 50° or more from the band) all of it. On the green side it
    ///   fades in over GreenApproach°, so a green's yellow-green neighbour is a fresh lime; on the warm side over
    ///   WarmApproach°, so a brown's amber neighbour stays a brown beside it rather than a light tan;
    /// - the colour's chroma, from GrayChroma to LiftChroma, and its lightness, from LiftDarkFrom to LiftDarkTo: a muted
    ///   or near-black colour's hue turns by degrees with one step of a channel, and its partners would turn and jump
    ///   with it; they stay at its (held) lightness instead.
    private const double MurkyFrom = 60, MurkyTo = 130, MurkyLight = 0.8, MurkyEdge = 20, GreenApproach = 10, WarmApproach = 50;

    private const double LiftChroma = 0.06, LiftDarkFrom = 0.1, LiftDarkTo = 0.2;

    /// How much (0-1) a partner turned to hue `to` from a colour (l, chroma, from) is lifted toward MurkyLight.
    private static double Lift(double l, double chroma, double from, double to) =>
        Smooth(InBand(to)) * Smooth(OffBand(from)) * Smooth(Ramp(chroma, GrayChroma, LiftChroma)) * Smooth(Ramp(l, LiftDarkFrom, LiftDarkTo));

    /// Where x is between `from` (0) and `to` (1), held to 0-1.
    private static double Ramp(double x, double from, double to) => Math.Clamp((x - from) / (to - from), 0, 1);

    /// 1 inside the band, 0 outside it, across 2 × MurkyEdge° centred on each end.
    private static double InBand(double hue)
    {
        double h = Turn(hue);
        return Ramp(Math.Min(h - (MurkyFrom - MurkyEdge), MurkyTo + MurkyEdge - h), 0, 2 * MurkyEdge);
    }

    /// 0 inside the band, 1 far enough outside it (WarmApproach° below it, GreenApproach° above it).
    private static double OffBand(double hue)
    {
        double h = Turn(hue);
        if (h >= MurkyFrom && h < MurkyTo) return 0;
        return Math.Min(Ramp(Turn(MurkyFrom - h), 0, WarmApproach), Ramp(Turn(h - MurkyTo), 0, GreenApproach));
    }

    private static double Turn(double hue) => ((hue % 360) + 360) % 360;

    /// Smoothstep: 0 at 0 and 1 at 1, flat at both, so a lift fading in has no corner.
    private static double Smooth(double x) => x * x * (3 - 2 * x);

    /// Opposite hues meet at 180°; a half degree less fixes which way round a gradient between them turns.
    private const double Opposite = 179.5;

    /// The hues toward sunset (coral) and sea (blue-teal), and the ones taken instead by a colour already that hue.
    private const double SunsetHue = 35, PinkHue = 0, OceanHue = 215, TealHue = 185, TowardNear = 20, TowardPull = 0.7;

    /// A shade turns DeepTurn toward cool blue, the way shadows look; a yellow's turns toward amber instead, as one
    /// turned toward green looks like olive.
    private const double DeepTurn = 8, DeepCoolHue = 265, YellowFrom = 65, YellowTo = 120, DeepYellowTurn = 12;

    private static double Deepened(double h)
    {
        if (h >= YellowFrom && h < YellowTo) return h - DeepYellowTurn;
        double turn = ((DeepCoolHue - h + 540) % 360) - 180;
        return h + Math.Sign(turn) * Math.Min(DeepTurn, Math.Abs(turn));
    }

    /// Where a "toward" gradient ends: the target's hue (`instead` when the colour already has about that hue, so it
    /// still goes somewhere), at a lightness and chroma most of the way from the colour's to the target's.
    private static Color Toward(double l, double c, double h, (double l, double c, double h) target, double instead)
    {
        double apart = Math.Abs(((target.h - h + 540) % 360) - 180);
        return Oklch.Map(l + (target.l - l) * TowardPull, c + (target.c - c) * TowardPull, apart < TowardNear ? instead : target.h);
    }

    /// Bloom's own named two-colour gradients (made here; no outside list). The view shows the ones nearest the colour.
    public static readonly (string name, Color a, Color b)[] Presets =
    {
        (Tr("벚꽃 잎", "Cherry Blossom"), C(0xFBC2D4), C(0xF06A9A)),
        (Tr("자정 장미", "Midnight Rose"), C(0x3A1C4A), C(0xD8487A)),
        (Tr("복숭아 아침", "Peach Morning"), C(0xFFD3A8), C(0xFF8A7A)),
        (Tr("잘 익은 감", "Ripe Persimmon"), C(0xFFB347), C(0xE8553D)),
        (Tr("레몬 사탕", "Lemon Drop"), C(0xFFF3A0), C(0xFFC93C)),
        (Tr("풋사과", "Green Apple"), C(0xD4F28A), C(0x5DBB63)),
        (Tr("숲속 이끼", "Forest Moss"), C(0x9CC58A), C(0x2F5D3A)),
        (Tr("박하", "Peppermint"), C(0xC9F7E4), C(0x3CBFA0)),
        (Tr("얕은 바다", "Shallow Sea"), C(0x8EE6E0), C(0x2A8FBF)),
        (Tr("새벽 하늘", "Dawn Sky"), C(0xA9C8FF), C(0x5B6EE1)),
        (Tr("깊은 밤", "Deep Night"), C(0x1E2A5A), C(0x6A4FC8)),
        (Tr("라벤더 들판", "Lavender Field"), C(0xD9C8FF), C(0x8D6BE0)),
        (Tr("포도알", "Grape"), C(0xB86BD9), C(0x5A2A8C)),
        (Tr("모래 언덕", "Sand Dune"), C(0xF3E2C3), C(0xC79A6B)),
        (Tr("숯과 재", "Charcoal & Ash"), C(0x5C5C66), C(0x1C1C22)),
        (Tr("오로라", "Aurora"), C(0x5EF2C2), C(0x7A5CF0)),
    };

    private static Color C(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// The presets nearest the colour, by OKLab distance anchored at each preset's two ends (Oklch.ToGradient), so
    /// lightness and chroma count as much as hue (a dark colour meets a preset's dark end, not a pale preset of its hue),
    /// and a gray meets a gray preset rather than a green one whose line passes near it.
    public static IEnumerable<(string name, Color a, Color b)> PresetsNear(Color c, int count) =>
        Presets.OrderBy(x => Oklch.ToGradient(c, new[] { x.a, x.b })).Take(count);
}

/// One palette kept in colors.json: its colours (HEX) and their shares, the largest first; the count asked for; when its
/// picture was picked; and that picture (its Bloom Lens copy under Local\lens, while kept there), to make it again from.
internal sealed class SavedPalette
{
    public List<string> Colors { get; set; } = new();
    public List<double> Shares { get; set; } = new();
    public int Count { get; set; } = PaletteExtract.DefaultCount;
    public string? Source { get; set; }
    public DateTime At { get; set; }

    /// After colors.json: only the colours that read (as #RRGGBB), each with its share (0–1; 0 when there is none), the
    /// count kept to 3–10; false when no colour is left.
    public bool Clean()
    {
        var colors = new List<string>();
        var shares = new List<double>();
        if (Colors is { } given)
            for (int i = 0; i < given.Count; i++)
            {
                if (given[i] is not { } text || ColorBook.Parse(text) is not { } c) continue;
                colors.Add(ColorBook.Hex(c));
                shares.Add(Shares is { } s && i < s.Count ? Math.Clamp(s[i], 0, 1) : 0);
            }
        Colors = colors;
        Shares = shares;
        Count = Math.Clamp(Count, PaletteExtract.MinCount, PaletteExtract.MaxCount);
        return colors.Count > 0;
    }

    /// Its colours read back with their shares (a HEX that doesn't read is left out).
    public List<PaletteColor> Read()
    {
        var list = new List<PaletteColor>();
        for (int i = 0; i < Colors.Count; i++)
            if (ColorBook.Parse(Colors[i]) is { } c) list.Add(new PaletteColor(c, i < Shares.Count ? Shares[i] : 0));
        return list;
    }
}
