using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's colours for what sits inside a window (Palette.Dew): the selected row, the menus, the controls. Like the
/// palette's own they are shared and changed in place, so a theme or accent switch repaints what uses them. The values
/// are the approved frame's (dew.css, direction b): the dark theme's are light over dark glass, the light theme's
/// dark over light glass.
internal sealed class DewInk
{
    /// The selected row: the accent darkened until OffWhite words read on it (Accents.SelectionShade), a light line
    /// along its top and a shade along its bottom. The key caps on it sink (KeySel). The shade comes from the accent's
    /// light-theme colour in both themes, so a row is the same in each (rose: #CB3967) and the dark theme's paler
    /// accent does not make it pinker; Apply and Recolor are given that colour. In the dark theme a shade that would
    /// melt into the glass (gray, a dark colour of one's own) is lifted until it stands out (Accents.SelectionShade).
    /// An icon's tile on it is one light fill in both themes (TileSel): the themes' own tiles are a light one and a
    /// dark one, which made the same row two different ones.
    public readonly SolidColorBrush Sel = new(), SelTop = new(), SelBottom = new(), KeySel = new(), TileSel = new();

    /// A coloured tile on the selected row (the settings sidebar's): a light ring just outside it and a light along
    /// its top (the frame's `.row.sel .app`), so a tile near the row's own shade (gray on gray) keeps its shape.
    public readonly SolidColorBrush TileRing = new(), TileRingTop = new();

    /// A settings line the keys are on (not Selectable, so not filled with Sel): one light step over its card, which
    /// a darker one would leave as a ring round it.
    public readonly SolidColorBrush Current = new();

    /// A menu or popup list: its fill, the line just inside its edge (bright along the top, fading down) and the dark
    /// line just outside it. A popup is a window of its own with no backdrop to blur, so the fill is opaque: see-through,
    /// the words under it would show as ghost letters.
    public readonly SolidColorBrush Menu = new(), Outer = new();
    public readonly LinearGradientBrush Rim = new() { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };

    /// A switch: its track while off, its knob and the shade under the knob.
    public readonly SolidColorBrush Off = new(), Knob = new(), KnobShade = new();

    /// A switch that is on: its knob over the accent. Knob, or where the accent is too close to it for the knob to
    /// show (gray, a pale colour of one's own) the ink written on the accent (Palette.AccentInk), so on reads at a
    /// glance whatever the colour. Kept by Palette whenever the accent or the theme changes (OnAccent).
    public readonly SolidColorBrush KnobOn = new();

    /// A thin ring just outside an off switch's knob: none in the dark theme; in the light theme a faint dark line, as a
    /// near-white knob on the faint track (and that track on the light glass) is all but lost.
    public readonly SolidColorBrush KnobRing = new();

    /// A segmented choice: the well, the chosen option and the shade under it; the well's inner top shadow.
    public readonly SolidColorBrush Seg = new(), SegOn = new(), SegOnShade = new(), WellTop = new();

    /// A button: its fill, the fill under the pointer and the light along its top.
    public readonly SolidColorBrush Ctl = new(), CtlHover = new(), In = new();

    /// A button's hairline round it: none in the dark theme; in the light theme the default style's edge, as a white
    /// face on a settings card (one opaque light step away) would leave only its words.
    public readonly SolidColorBrush CtlEdge = new();

    /// A key cap's fill, a thin slider's track.
    public readonly SolidColorBrush Kbd = new(), Thin = new();

    private readonly GradientStop rimTop = new() { Offset = 0 }, rimMid = new() { Offset = 0.35 }, rimEnd = new() { Offset = 1 };

    public DewInk()
    {
        Rim.GradientStops.Add(rimTop);
        Rim.GradientStops.Add(rimMid);
        Rim.GradientStops.Add(rimEnd);
    }

    private bool dark;

    public void Apply(bool dark, Color accent)
    {
        this.dark = dark;
        if (dark)
        {
            Set(SelTop, 0x2EFFFFFF);
            Set(SelBottom, 0x1F040408);
            Set(Menu, 0xFF222227);
            Set(Outer, 0x8C040408);
            rimTop.Color = C(0x3DFFFFFF);
            rimMid.Color = C(0x12FFFFFF);
            rimEnd.Color = C(0x0AFFFFFF);
            Set(Off, 0x33FFFFFF);
            Set(Knob, 0xFFF4F4F5);
            Set(KnobRing, 0x00FFFFFF);
            Set(Seg, 0x12FFFFFF);
            Set(SegOn, 0x30FFFFFF);
            Set(Ctl, 0x1FFFFFFF);
            Set(CtlHover, 0x2BFFFFFF);
            Set(In, 0x1CFFFFFF);
            Set(CtlEdge, 0x00FFFFFF);
            Set(Kbd, 0x1AFFFFFF);
            Set(Thin, 0x2BFFFFFF);
            Set(WellTop, 0x3D040408);
            Set(Current, 0x0FFFFFFF);
        }
        else
        {
            Set(SelTop, 0x33FAFAFA);
            Set(SelBottom, 0x1A040408);
            Set(Menu, 0xFFF6F6F9);
            Set(Outer, 0x21111111);
            rimTop.Color = C(0xF0F8F8F8);
            rimMid.Color = C(0x80F8F8F8);
            rimEnd.Color = C(0x4DF8F8F8);
            Set(Off, 0x26111111);
            Set(Knob, 0xFFFAFAFA);
            Set(KnobRing, 0x33111111);
            Set(Seg, 0x11111111);
            Set(SegOn, 0xFFFAFAFA);
            Set(Ctl, 0xD1FAFAFA);
            Set(CtlHover, 0xF2FAFAFA);
            Set(In, 0xE6FAFAFA);
            Set(CtlEdge, 0x1A111111);
            Set(Kbd, 0x12111111);
            Set(Thin, 0x1C111111);
            Set(WellTop, 0x17040408);
            Set(Current, 0x17111111); // the default style's step (1.22:1 on its card)
        }
        Set(KeySel, 0x33040408);
        Set(TileSel, 0x24FFFFFF);
        Set(TileRing, 0x59FAFAFA);
        Set(TileRingTop, 0x59FFFFFF);
        Set(KnobShade, 0x4D040408);
        Set(SegOnShade, 0x2E040408);
        Recolor(accent);
    }

    /// The accent alone changed (설정 > 일반 > 직접 고른 색 while it is dragged).
    public void Recolor(Color accent) => Sel.Color = Accents.SelectionShade(accent, dark);

    /// What lies on the accent as the theme shows it (`shown`, Palette.Accent), with `ink` the words written on it
    /// (Palette.AccentInk): an on switch's knob that stands out from it at least as a selected row from the glass
    /// (Accents.SelectionStandOut).
    public void OnAccent(Color shown, Color ink) =>
        KnobOn.Color = Accents.Contrast(Knob.Color, shown) >= Accents.SelectionStandOut ? Knob.Color : ink;

    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static void Set(SolidColorBrush b, uint argb) => b.Color = C(argb);
}
