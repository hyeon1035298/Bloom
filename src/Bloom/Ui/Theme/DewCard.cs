using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A card that is a window of its own, drawn by WPF over a see-through window (the notices, the timer card), in 이슬:
/// one line round it that is the rim's light at the top and the dark outer line down the sides and along the bottom
/// (a WPF border is one line; the glass windows draw the two apart), and a darker shadow. Its window keeps the
/// margins it has, so the cards sit where they always did; the shadow is held to the room they leave. The default
/// style's cards are left exactly as they were built.
internal static class DewCard
{
    /// `card` in the style shown now and again on a switch of style while it is open (SmoothBorder.Look): 이슬's look,
    /// or the line it was built with and the default style's shadow (`blur`, `depth`, `opacity`).
    public static void Follow(SmoothBorder card, double blur, double depth, double opacity)
    {
        var line = card.BorderBrush;
        var thickness = card.BorderThickness;
        card.Look = c =>
        {
            if (Dress(c)) return;
            c.BorderBrush = line;
            c.BorderThickness = thickness;
            c.Lift(blur, depth, opacity);
        };
    }

    /// The shadow's blur and drop (dip): the room the cards' windows leave round them (the default style's shadow
    /// fills it), deeper in the dark theme and softer in the light one, as the frame's --shadow-in.
    private const double Blur = 16, Depth = 2, DarkOpacity = 0.5, LightOpacity = 0.22;

    /// `card` in 이슬's look when 이슬 is on; true if it was dressed (the caller then skips its own shadow).
    private static bool Dress(SmoothBorder card)
    {
        if (!UiStyle.Dew) return false;
        bool dark = Theme.P.Dark;
        card.BorderBrush = Line(dark);
        card.BorderThickness = new Thickness(1);
        card.Lift(Blur, Depth, dark ? DarkOpacity : LightOpacity);
        return true;
    }

    /// Top to bottom: the rim's top light, then by the rim's middle the outer line, which runs on to the bottom.
    private static Brush Line(bool dark)
    {
        var look = DewLook.For(dark);
        var line = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        line.GradientStops.Add(new GradientStop(look.RimTop, 0));
        line.GradientStops.Add(new GradientStop(look.Edge, DewLook.RimMidAt));
        line.GradientStops.Add(new GradientStop(look.Edge, 1));
        line.Freeze();
        return line;
    }
}
