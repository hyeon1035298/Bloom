using System;
using System.Windows.Media;

namespace Bloom.Ui;

/// The one main step of what is shown (열기, 확인, 보내기): the button's fill and the words on it.
internal sealed partial class Palette
{
    public readonly SolidColorBrush Main = new(), MainInk = new(), MainOver = new(), DangerOver = new();
    private Color mainDown, dangerDown;

    /// A question or approval inside a conversation, a step above the page's own card.
    public readonly SolidColorBrush LeadPane = new();

    /// After the grays and the accent are set.
    private void PaintMain()
    {
        MainInk.Color = AccentInk.Color;
        Main.Color = Under(AccentInk.Color, Accent.Color);
        MainOver.Color = Under(MainInk.Color, Shade(Main.Color, MainInk.Color, 0.08));
        mainDown = Under(MainInk.Color, Shade(Main.Color, MainInk.Color, 0.20));
        DangerOver.Color = Under(DangerInk.Color, Shade(DangerFill.Color, Solid.Color, 0.08));
        dangerDown = Under(DangerInk.Color, Shade(DangerFill.Color, Solid.Color, 0.20));
        AccentKey.Color = Thin(MainInk.Color == OffWhite ? Color.FromRgb(0x18, 0x18, 0x1B) : OffWhite);
        if (litInAccent) (On.Color, OnFg.Color) = (Main.Color, MainInk.Color);
        accentWords = AccentText.Color;
    }

    private static Color Shade(Color ground, Color ink, double share)
    {
        byte Channel(byte x, byte y) => (byte)Math.Round(x + (y - x) * share);
        return Color.FromRgb(Channel(ground.R, ink.R), Channel(ground.G, ink.G), Channel(ground.B, ink.B));
    }

    /// A second step past hover. The tint is laid over the plate alone, including a translucent one.
    internal Color Pressed(SolidColorBrush ground)
    {
        if (ground == Main || ground == MainOver) return mainDown;
        if (ground == DangerFill || ground == DangerOver) return dangerDown;
        Color c = ground.Color, ink = Hover.Color;
        double behind = c.A * (1 - ink.A / 255.0), alpha = ink.A + behind;
        if (alpha == 0) return c;
        var result = Shade(c, ink, ink.A / alpha);
        result.A = (byte)Math.Round(alpha);
        return result;
    }

    /// The accent as a ground for words in `ink`: lighter, or darker, by no more than they need to be read on it.
    private static Color Under(Color ink, Color accent)
    {
        const double least = 4.5, step = 0.01;
        var (h, s, l) = Hsl.From(accent);
        double away = Hsl.From(ink).l < l ? step : -step;
        while (Accents.Contrast(ink, accent) < least && l is > 0 and < 1) accent = Hsl.To(0xFF, h, s, l = Math.Clamp(l + away, 0, 1));
        return accent;
    }
}
