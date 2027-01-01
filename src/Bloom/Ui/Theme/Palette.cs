using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Bloom.Ui;

/// Colour tokens. The brushes are shared and mutated in place, so a theme switch repaints every element that uses them.
/// Each style has a table of its own for them (Palette.Default.cs, Palette.Glass.cs); one accent goes over it, rose by
/// default (#ff7a9e dark, #e04e78 light), used only for what is on: a switch, a lit line, the caret.
internal sealed partial class Palette
{
    /// The window's ground where no glass is drawn, and what is written: the words, quieter ones, the quietest.
    public readonly SolidColorBrush Solid = new(), Text = new(), TextDim = new(), TextFaint = new();

    /// The quietest words where they lie on the window itself, with no card under them.
    public readonly SolidColorBrush TextOnFrame = new();

    /// The accent, thin under what is on, as words, and what is written on it.
    public readonly SolidColorBrush Accent = new(), AccentSoft = new(), AccentText = new(), AccentInk = new();

    /// A hairline, and one between a card's rows; the outlines of what is off (Edge: a key, EdgeStrong: a field).
    public readonly SolidColorBrush Line = new(), Rule = new(), Edge = new(), EdgeStrong = new();

    /// A card of a page and the line round it; a plane raised over it; and one that lies over other things (what is carried
    /// across a page, a bar over it) and hides them.
    public readonly SolidColorBrush Card = new(), CardLine = new(), Raised = new(), Lifted = new();

    /// A card of a view's own (a day, a note, a file): on the window, or on the card the whole view lies on where the
    /// style has one (ContentCard); the same under the pointer, and the one that is chosen.
    public readonly SolidColorBrush Pane = new(), PaneOver = new(), PaneOn = new();

    /// The part of a home block that stands before the rest, as what waits for the user, and the line it ends with: where a
    /// theme's cards are as light as can be the line alone parts it from the rest, else its tone does.
    public readonly SolidColorBrush Lead = new(), LeadLine = new();

    /// Over what the pointer is on, and the plane under what is chosen.
    public readonly SolidColorBrush Hover = new(), Selected = new();

    /// The tile behind an icon and its ink; the ink where it is the icon of a control that is off; the tile on the plane of
    /// what is chosen (SelectedTone), a step past it, which is also the plane of a switch that is on, and that under the
    /// pointer or chosen; and one that is lit (a switch that is on) and its ink.
    public readonly SolidColorBrush Tile = new(), TileFg = new(), TileOff = new(), TileOn = new(), TileOnHover = new(), On = new(), OnFg = new();

    /// A key cap and its ink; the cap on a tile, thin: a step from it whatever the tile lies on; and the cap inside an accent
    /// button, one step further from its ink.
    public readonly SolidColorBrush Key = new(), KeyFg = new(), TileKey = new(), AccentKey = new();

    /// A button, and the same under the pointer; and a small control lying on the window itself (a chip of the search line, a
    /// button of the footer).
    public readonly SolidColorBrush Btn = new(), BtnHover = new(), Chip = new();

    /// A segmented choice on a well of its own (Segmented): the well, and the plane under the option chosen; on a chosen
    /// row (SelectedTone) the well sinks into the row's plane instead of adding to it, so the option still stands out. A
    /// field on an opened row does the same.
    public readonly SolidColorBrush SegWell = new(), SegOn = new(), SegWellOn = new();

    /// What a value has yet to reach; a switch's track while it is off; the scroll bar's thumb; and a bar of a chart beside the
    /// one in the accent, that of a day off and of a working day.
    public readonly SolidColorBrush Track = new(), Off = new(), Thumb = new(), Bar = new(), BarDay = new();

    /// The floor between the home’s plates. Where the frame shows through, there is no floor.
    public SolidColorBrush? HomeFloor => paneIsCard ? Well : null;

    /// Where something is typed, sunk into what it is on; under code; and the deeper ground of a block of code or a stage.
    public readonly SolidColorBrush Well = new(), Code = new(), CodeWell = new();

    /// A few words over a window for a moment, and the line round it.
    public readonly SolidColorBrush Popup = new(), PopupLine = new();

    /// The plane under selected words.
    public readonly SolidColorBrush Selection = new();

    /// What grows out of the window's edge over a view (PastChats): its fill, which hides what is behind it, its outline,
    /// and the dot of something waiting on it (a mark, so it can be clearer than Warn's words).
    public readonly SolidColorBrush Dock = new(), DockLine = new(), DockDot = new();

    /// Each AI's own colour, for its mark (AiMark) and the bars in its answers (WideAnswer): the companies' hues, evened
    /// out so none is louder than the others on the theme's ground.
    public readonly SolidColorBrush Claude = new(), ChatGpt = new(), Gemini = new();

    /// States: working, a warning, what cannot be undone, and the fill of a button that does it.
    public readonly SolidColorBrush Ok = new(), Warn = new(), Danger = new(), DangerFill = new();

    /// The lightest colour Bloom draws, in both themes: the words on DangerFill, and the marks and words it lays over
    /// the screen or over a colour. Not pure white, which glares.
    public static readonly Color OffWhite = Color.FromRgb(0xFA, 0xFA, 0xFA);
    public static readonly SolidColorBrush OffWhiteBrush = Frozen(OffWhite);

    /// The words on DangerFill: off-white in both themes.
    public readonly SolidColorBrush DangerInk = new(OffWhite);

    /// Text as it is now, in a brush that never changes: for long text that is drawn anew with every theme and style (an
    /// answer). WPF lists every line drawn in a brush that may still change, and goes through the whole list for each
    /// line it adds.
    public SolidColorBrush TextStill => textStill.Color == Text.Color ? textStill : textStill = Frozen(Text.Color);
    private SolidColorBrush textStill = Frozen(OffWhite);

    /// Selected controls on PC level sliders.
    public readonly DeskInk Desk = new();

    public readonly SolidColorBrush Workspace = new(), Paper = new();
    public bool Dark { get; private set; }

    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// The colours of a style (UiStyle's keys), for a picture of it whichever one is in use.
    public static Palette Of(string style, bool dark, AccentPreset? accent)
    {
        var p = new Palette();
        p.Apply(dark, accent, style);
        return p;
    }

    public void Apply(bool dark, AccentPreset? accent) => Apply(dark, accent, UiStyle.Key);

    private void Apply(bool dark, AccentPreset? accent, string of)
    {
        style = of;
        Dark = dark;
        Screens(dark);
        if (UiStyle.IsGlass(of)) Glass(dark);
        else Default(dark);
        Desk.Apply(dark);
        Pieces(dark);
        plain = (Text.Color, TextDim.Color, TextFaint.Color, TextOnFrame.Color, Ok.Color, Warn.Color, Danger.Color);
        DangerInk.Color = OffWhite;
        ContrastTheme = false;
        if (accent is { Key: not "rose" } a) Recolor(dark, a);
        else Rose(dark);
        PaintMain();
        FollowGlass();
        if (ReferenceEquals(this, Theme.P) && System.Windows.SystemParameters.HighContrast) SystemContrast();
        // The navigation plane and its inset page form one window. The translucent style
        // leaves the compositor visible instead of putting a second solid window over it.
        Workspace.Color = ContrastTheme ? Solid.Color : UiStyle.IsGlass(of) ? Colors.Transparent : C(dark ? 0xFF0E0E10 : 0xFFF8F8F8);
        Paper.Color = ContrastTheme ? Solid.Color : of == UiStyle.LiquidKey ? Colors.Transparent : UiStyle.IsGlass(of)
            ? C(dark ? 0x26141416u : 0x48FFFFFFu)
            : C(dark ? 0xFF141416 : 0xFFFFFFFF);
    }

    private string? style; // the one whose colours it holds

    /// The colours of the style in use, where they are still another one's. Before anything is drawn again for a style:
    /// a border keeps the shades of the surface it was last drawn as.
    public void FollowStyle()
    {
        if (style is not null && style != UiStyle.Key) Apply(Dark, Accents.Current);
    }

    // the style's own (Default, Glass): whether a view's own cards are such ones as a page's too, and whether what is lit has
    // the accent's colour
    private bool paneIsCard, litInAccent;

    /// The accent alone, in the theme shown (설정 > 테마 > 직접 고른 색 while it is dragged): the brushes change in place
    /// and nothing else is told.
    public void Recolor(AccentPreset a)
    {
        if (ContrastTheme) return;
        Recolor(Dark, a);
        PaintMain();
        PaintMark();
    }

    /// The accent there is while none is picked.
    private void Rose(bool dark)
    {
        Set(Accent, dark ? 0xFFFF7A9E : 0xFFE04E78);
        Set(AccentSoft, dark ? 0x1FFF7A9Eu : 0x1FE04E78u);
        Set(AccentText, dark ? 0xFFFF8EAE : 0xFFCC3D68);
        Set(AccentInk, dark ? 0xFF18181B : 0xFFFAFAFA);
        Set(Selection, dark ? 0x59FF7A9Eu : 0x4DE04E78u);
    }

    /// Another colour from the settings: the accent and its soft / text / selection shades. The grays stay as they are.
    private void Recolor(bool dark, AccentPreset a)
    {
        var acc = C(dark ? a.Dark : a.Light);
        var (ah, asat, al) = Hsl.From(acc);
        Accent.Color = acc;
        AccentSoft.Color = Color.FromArgb(0x1F, acc.R, acc.G, acc.B);
        Selection.Color = Color.FromArgb((byte)(dark ? 0x59 : 0x4D), acc.R, acc.G, acc.B);
        AccentText.Color = Hsl.To(0xFF, ah, asat, Math.Clamp(al + (dark ? 0.05 : -0.06), 0, 1));
        AccentInk.Color = InkOn(acc, dark);
    }

    private static Color Thin(Color ink) => Color.FromArgb(0x24, ink.R, ink.G, ink.B);

    /// The colour of an AI's mark by its account kind ("claude", "chatgpt", "gemini"); null for another.
    public SolidColorBrush? Brand(string? kind) => kind switch { "claude" => Claude, "chatgpt" => ChatGpt, "gemini" => Gemini, _ => null };

    /// The text on the accent `acc` (a primary button) in the dark or light theme: the theme's own ink, or the other one
    /// when a pale or deep colour leaves it under 3:1 and the other reads better.
    internal static Color InkOn(Color acc, bool dark)
    {
        Color ink = dark ? Color.FromRgb(0x18, 0x18, 0x1B) : Color.FromRgb(0xFA, 0xFA, 0xFA);
        Color other = dark ? Color.FromRgb(0xFA, 0xFA, 0xFA) : Color.FromRgb(0x18, 0x18, 0x1B);
        double own = Accents.Contrast(ink, acc);
        return own >= Accents.MinContrast || own >= Accents.Contrast(other, acc) ? ink : other;
    }

    private static void Set(SolidColorBrush b, uint argb) => b.Color = C(argb);

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}

/// A UI colour the user can pick (설정 > 테마 > 강조색): the accent for dark and light.
internal sealed record AccentPreset(string Key, string Name, uint Dark, uint Light, bool Gray = false)
{
    public double Hue => Hsl.From(Color.FromArgb(0xFF, (byte)(Dark >> 16), (byte)(Dark >> 8), (byte)Dark)).h;
}

internal static class Accents
{
    /// The first is the one a fresh install has.
    public static readonly AccentPreset[] All =
    {
        new("gray", Tr("그레이", "Gray"), 0xFFE4E4E4, 0xFF2E2E2E, true),
        new("rose", Tr("장미", "Rose"), 0xFFFF7A9E, 0xFFE04E78),
        new("lavender", Tr("라벤더", "Lavender"), 0xFFB49CFF, 0xFF7B5BDB),
        new("sky", Tr("하늘", "Sky"), 0xFF4FB0FE, 0xFF3881E5),
        new("mint", Tr("민트", "Mint"), 0xFF5ED3AE, 0xFF168F6C),
        new("tangerine", Tr("귤", "Tangerine"), 0xFFFF9B5E, 0xFFD9652A),
        new("lemon", Tr("레몬", "Lemon"), 0xFFEDC94F, 0xFFA87C00),
    };

    public static AccentPreset? Find(string? key) => Array.Find(All, a => a.Key == key);

    public const string CustomKey = "custom";

    /// The preset that stands in for a gray accent where a hue is needed: ink over a picture, the next series of a chart.
    public const string GrayStandIn = "sky";

    /// The accent the settings name: a preset, or "custom" (a #RRGGBB the user typed); the first when there is none.
    public static AccentPreset Current => Resolve(Core.Settings.Current.Accent, Core.Settings.Current.AccentCustom) ?? All[0];

    public static AccentPreset? Resolve(string? key, string? custom) =>
        key == CustomKey ? (TryParse(custom, out var c, out _) ? Custom(c) : null) : Find(key);

    /// "#3A7BD5" (the # may be left out) → its colour; otherwise why not, in the UI's language.
    public static bool TryParse(string? text, out Color color, out string error)
    {
        color = default;
        string t = (text ?? "").Trim();
        if (t.StartsWith('#')) t = t[1..];
        if (t.Length == 0)
        {
            error = Tr("색 코드를 적으세요 (예 #3A7BD5)", "Enter a color code (e.g. #3A7BD5)");
            return false;
        }
        if (t.Length != 6 || !t.All(Uri.IsHexDigit))
        {
            error = Tr("#과 16진수 6자리(0-9, A-F)로 적으세요 (예 #3A7BD5)", "Enter # followed by 6 hex digits (0-9, A-F) (e.g. #3A7BD5)");
            return false;
        }
        uint v = Convert.ToUInt32(t, 16);
        color = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        error = "";
        return true;
    }

    /// The typed colour is the light theme's accent; the dark one is the same hue, lifted (the presets' pairs are 0.15-0.22 apart in lightness).
    public static AccentPreset Custom(Color c)
    {
        var (h, s, l) = Hsl.From(c);
        var dark = Hsl.To(0xFF, h, s, Math.Max(l, Math.Min(0.86, l + 0.18)));
        uint U(Color x) => 0xFF000000u | (uint)x.R << 16 | (uint)x.G << 8 | x.B;
        return new AccentPreset(CustomKey, Tr("직접", "Custom"), U(dark), U(c), s < 0.06);
    }

    /// The window's ground in each theme (the default style's Palette.Solid), which an accent that is on is seen against.
    public static readonly Color DarkGround = Color.FromRgb(0x14, 0x14, 0x16), LightGround = Color.FromRgb(0xF8, 0xF8, 0xF8);

    /// The least contrast a lit switch needs against its ground (WCAG's 3:1 for what is not text).
    public const double MinContrast = 3;

    /// The dark theme's colour for a light one: the same hue, 0.18 lighter, up to 0.86 (Custom's rule).
    public static Color DarkOf(Color light) => Swatch(Custom(light), true);

    /// The light theme's colour for a dark one: 0.18 darker, down to 0.08; one lighter than 0.86 stays as it is.
    public static Color LightOf(Color dark)
    {
        var (h, s, l) = Hsl.From(dark);
        return l > 0.86 ? Color.FromRgb(dark.R, dark.G, dark.B) : Hsl.To(0xFF, h, s, Math.Max(0.08, l - 0.18));
    }

    /// The colour kept (AccentCustom, the light theme's) for one picked while `dark` shows.
    public static Color Stored(Color shown, bool dark) => dark ? LightOf(shown) : Color.FromRgb(shown.R, shown.G, shown.B);

    /// WCAG relative luminance (0 black - 1 white).
    public static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            double x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// WCAG contrast ratio, 1 to 21.
    public static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// The contrast of the pair a light colour makes, each against its theme's ground.
    public static (double dark, double light) Contrasts(Color light) => (Contrast(DarkOf(light), DarkGround), Contrast(light, LightGround));

    public static bool Visible(Color light)
    {
        var (d, l) = Contrasts(light);
        return d >= MinContrast && l >= MinContrast;
    }

    /// 보이게 맞추기: the nearest OKLCH lightness at which both colours of the pair stand out from their grounds, OKLCH
    /// hue and chroma held (VisibleAccent); with none, the one where the weaker of the two is strongest.
    public static Color MakeVisible(Color light) => VisibleAccent.Of(light);

    public static Color Swatch(AccentPreset a, bool dark)
    {
        uint v = dark ? a.Dark : a.Light;
        return Color.FromArgb(0xFF, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    /// 직접's dot while no colour is kept for it.
    private static readonly Color NoCustom = Color.FromRgb(0x8C, 0x8C, 0x90);

    /// A colour picker's dots in the theme shown (`dark`): every preset, then 직접 in the colour kept for it (`custom`),
    /// gray while there is none.
    public static IEnumerable<(string key, string name, Color colour)> Dots(string? custom, bool dark)
    {
        bool ok = TryParse(custom, out var c, out _);
        return All.Select(a => (a.Key, a.Name, Swatch(a, dark))).Append((CustomKey, Tr("직접", "Custom"), ok ? (dark ? DarkOf(c) : c) : NoCustom));
    }

    /// The pair (dark theme's, light theme's) the colour picker opens on: the typed colour while 직접 is in use, else
    /// the accent in use (the first when there is none).
    public static (Color dark, Color light) PickerStart(string? key, string? custom)
    {
        if (key == CustomKey && TryParse(custom, out var c, out _)) return (DarkOf(c), c);
        var a = Resolve(key, custom) ?? All[0];
        return (Swatch(a, true), Swatch(a, false));
    }
}

/// Hue (0-360), saturation and value (0-1): the colour picker's square (s across, v up) and hue strip.
internal static class Hsv
{
    public static (double h, double s, double v) From(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d < 1e-9 ? 0 : max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, max < 1e-9 ? 0 : d / max, max);
    }

    public static Color To(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360 / 60;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        double c = v * s, x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c;
        var (r, g, b) = (int)h switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        byte B(double t) => (byte)Math.Round(Math.Clamp(t + m, 0, 1) * 255);
        return Color.FromRgb(B(r), B(g), B(b));
    }
}

internal static class Hsl
{
    public static (double h, double s, double l) From(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    public static Color To(byte a, double h, double s, double l)
    {
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q, hk = h / 360;
        double Ch(double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return s < 1e-9 ? Color.FromArgb(a, B(l), B(l), B(l)) : Color.FromArgb(a, B(Ch(hk + 1.0 / 3)), B(Ch(hk)), B(Ch(hk - 1.0 / 3)));
    }
}
