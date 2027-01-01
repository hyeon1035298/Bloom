using System.Windows;

namespace Bloom.Ui;

/// The corners of the style shown, by what a place is (StyleForm.Corners). Shapes that mean something by their corners stay
/// out of this: circles and dots (half their size), the chat bubble's tail corner, pictures of an add-on's own look, the
/// markdown metrics that layout measures with.
internal static class Radii
{
    /// Past any control's half height: SmoothBorder (and Border) draw round ends at whatever height the control lays out to.
    public const double Capsule = 1000;

    /// Something pressed that is taller than this is no button or field any more: it has the corner of what lies on a card.
    public const double Tallest = 46;

    private static StyleCorners Now => StyleForm.Now.Corners;

    /// A window on glass, in dip (WindowGlass.Whole), and a small one.
    public static double Window => Now.Window;
    public static double Small => Now.Small;

    public static CornerRadius Panel => new(Now.Panel);

    public static CornerRadius Card => new(Now.Card);

    public static CornerRadius Raised => new(Now.Raised);

    /// A large card of a view's own: as one on the window, or as one on the card the whole view lies on (ContentCard).
    public static CornerRadius Pane => StyleForm.Now.Bands.Card ? Raised : Card;

    public static CornerRadius Tile => new(Now.Tile);

    public static CornerRadius Block => new(Now.Block);

    public static CornerRadius Field => new(Now.Field);

    public static CornerRadius Menu => new(Now.Menu);

    public static CornerRadius Row => new(Now.Row);

    public static CornerRadius Key => new(Now.Key);

    /// A card whose corners that lie in a corner of the window are the larger ones.
    public static CornerRadius Plate(bool topLeft, bool topRight, bool bottomRight, bool bottomLeft)
    {
        var n = Now;
        double Of(bool outer) => outer ? n.Outer : n.Card;
        return new(Of(topLeft), Of(topRight), Of(bottomRight), Of(bottomLeft));
    }

    /// The plane a glyph or a mark sits on, `size` large, and an app's icon or what stands beside such ones.
    public static CornerRadius Seat(double size) => new(Now.Seat * size);
    public static CornerRadius App(double size) => new(Now.App * size);

    /// What is pressed or typed into, `height` tall: as it is laid out, or about as tall as its words make it. Where the
    /// style gives it round ends it has them whatever its height comes to.
    public static CornerRadius Control(double height)
    {
        if (height > Tallest) return Raised;
        double part = Now.Press;
        return new(part < 0.5 ? part * height : Capsule);
    }

    /// A line that is filled or drawn on (a level, a progress, a groove), `thick` across: round ends.
    public static CornerRadius Bar(double thick) => new(thick / 2);

    /// A piece of words that may wrap (a toast): a control's corner while it is one line, and once it wraps what lies on a
    /// card has, never a stadium. Followed as its height changes and on a style switch (SmoothBorder.Role); not laid out
    /// yet, it is taken for one line.
    public static void Fit(SmoothBorder b, double oneLine = Tallest, double? singleHeight = null)
    {
        b.Role = () => b.ActualHeight > oneLine ? Raised : Control(singleHeight ?? (b.ActualHeight > 0 ? b.ActualHeight : oneLine));
        b.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged) b.CornerRadius = b.Role();
        };
    }

    /// Only the top corners of `r` (a picture on top of a card, the card's own corners below).
    public static CornerRadius Top(CornerRadius r) => new(r.TopLeft, r.TopRight, 0, 0);

    /// `r` grown by `by` on every corner: a ring drawn round a shape, `by` out from its edge. Below 0 it shrinks: what lies
    /// that far inside a shape and follows its corners.
    public static CornerRadius Grown(CornerRadius r, double by) => new(Moved(r.TopLeft, by), Moved(r.TopRight, by), Moved(r.BottomRight, by), Moved(r.BottomLeft, by));

    private static double Moved(double radius, double by) => System.Math.Max(0, radius + by);
}
