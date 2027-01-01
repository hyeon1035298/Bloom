using System.Windows.Media;

namespace Bloom.Ui;

/// The colour the canvas marks with (the chosen thing's frame, the ruler's span, the chip in the ask line):
/// the accent, or the sky preset where the accent is a gray, which would be lost on a picture; and the ink on it. Worked
/// out again when the accent or the theme is another one.
internal static class StudioInk
{
    private static Color kept;
    private static SolidColorBrush mark = Frozen(default), ink = Frozen(default), span = Frozen(default);

    public static SolidColorBrush Mark
    {
        get
        {
            Fit();
            return mark;
        }
    }

    public static SolidColorBrush OnMark
    {
        get
        {
            Fit();
            return ink;
        }
    }

    /// The ruler under the chosen thing.
    public static SolidColorBrush Span
    {
        get
        {
            Fit();
            return span;
        }
    }

    /// The lines at every tenth of a picture: light, thin enough to see the picture through.
    public static readonly SolidColorBrush GridLine = Frozen(Color.FromArgb(0x59, Palette.OffWhite.R, Palette.OffWhite.G, Palette.OffWhite.B));

    /// What is to be put right on a picture: its lines and arrows, its plates and the words on them. They lie on
    /// pictures of any colour, so they are the same in both themes.
    public static readonly SolidColorBrush FixLine = Frozen(Color.FromRgb(0xB2, 0x4A, 0x00)), FixPlate = Frozen(Color.FromRgb(0xF2, 0xB9, 0x5A)), OnFixPlate = Frozen(Color.FromRgb(0x23, 0x1A, 0x08));

    /// `brush` as it is now, for OnRender: a theme's live brush keeps what is drawn with it, and with that the whole
    /// screen and its pictures, in memory for as long as the theme. What is drawn with this one has to be drawn again
    /// when the theme changes (StudioCanvas.Redraw).
    public static Brush Still(Brush brush) => (Brush)brush.GetCurrentValueAsFrozen();

    private const byte SpanAlpha = 0x42;

    private static void Fit()
    {
        var now = Accents.Current is { Gray: true } && Accents.Find(Accents.GrayStandIn) is { } sky ? Accents.Swatch(sky, Theme.P.Dark) : Theme.P.Accent.Color;
        if (now == kept) return;
        kept = now;
        mark = Frozen(now);
        ink = Frozen(Palette.InkOn(now, Theme.P.Dark));
        span = Frozen(Color.FromArgb(SpanAlpha, now.R, now.G, now.B));
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
