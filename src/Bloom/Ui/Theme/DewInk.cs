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

    /// A menu or popup list: its fill, the line just inside its edge (bright along the top, fading down) and the dark
    /// line just outside it. A popup is a window of its own with no backdrop to blur, so the fill is opaque: see-through,
    /// the words under it would show as ghost letters.
    public readonly SolidColorBrush Menu = new(), Outer = new();
    public readonly LinearGradientBrush Rim = new() { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };

    /// A switch: its track while off, its knob and the shade under the knob.
    public readonly SolidColorBrush Off = new(), Knob = new(), KnobShade = new();

    /// A segmented choice: the well, the chosen option and the shade under it; the well's inner top shadow.
    public readonly SolidColorBrush Seg = new(), SegOn = new(), SegOnShade = new(), WellTop = new();

    /// A button: its fill, the fill under the pointer and the light along its top.
    public readonly SolidColorBrush Ctl = new(), CtlHover = new(), In = new();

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
            Set(Seg, 0x12FFFFFF);
            Set(SegOn, 0x30FFFFFF);
            Set(Ctl, 0x1FFFFFFF);
            Set(CtlHover, 0x2BFFFFFF);
            Set(In, 0x1CFFFFFF);
            Set(Kbd, 0x1AFFFFFF);
            Set(Thin, 0x2BFFFFFF);
            Set(WellTop, 0x3D040408);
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
            Set(Seg, 0x11111111);
            Set(SegOn, 0xFFFAFAFA);
            Set(Ctl, 0xD1FAFAFA);
            Set(CtlHover, 0xF2FAFAFA);
            Set(In, 0xE6FAFAFA);
            Set(Kbd, 0x12111111);
            Set(Thin, 0x1C111111);
            Set(WellTop, 0x17040408);
        }
        Set(KeySel, 0x33040408);
        Set(TileSel, 0x24FFFFFF);
        Set(KnobShade, 0x4D040408);
        Set(SegOnShade, 0x2E040408);
        Recolor(accent);
    }

    /// The accent alone changed (설정 > 일반 > 직접 고른 색 while it is dragged).
    public void Recolor(Color accent) => Sel.Color = Accents.SelectionShade(accent, dark);

    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static void Set(SolidColorBrush b, uint argb) => b.Color = C(argb);
}
