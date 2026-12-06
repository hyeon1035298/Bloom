using System.Windows;

namespace Bloom.Ui;

/// Corner radii by role. Each place passes the radius it has always drawn (`def`): the default style returns it as it
/// is, so its pictures stay pixel for pixel; 이슬 (UiStyle.Dew) gives every place of one role the same radius.
/// Shapes that mean something by their corners stay out of this: circles and dots (half their size), the chat
/// bubble's tail corner, pictures of an add-on's own look, the markdown metrics that layout measures with.
internal static class Radii
{
    /// 이슬: a window, and a floating card that stands for one (a notice, an alarm, a panel over the screen).
    public const double DewWindow = 16;

    /// The default style's glass window: the corner Windows rounded it to before Bloom drew its own glass (DWM's
    /// DWMWCP_ROUND).
    public const double DefaultWindow = 8;

    /// A glass window's corner in the style shown (DewGlass.Whole, the launcher's one piece).
    public static double GlassWindow => UiStyle.Dew ? DewWindow : DefaultWindow;

    /// 이슬: how far a card sits in from the window's edge; its radius is the window's less that, so the two curves
    /// run side by side.
    public const double DewInset = 4;

    /// 이슬: a card, panel or module inside a window.
    public const double DewCard = DewWindow - DewInset;

    /// 이슬: a menu or popup list.
    public const double DewMenu = 12;

    /// 이슬: a row of a list or a menu, a sidebar item.
    public const double DewRow = 7;

    /// 이슬: a key cap, a rounded square however short (a capsule would read as a badge, not a key).
    public const double DewKey = 6;

    /// 이슬: a control this tall or shorter (a button, field, key, chip, badge, track) is a capsule.
    public const double CapsuleMax = 36;

    /// Past any control's half height: SmoothBorder (and Border) draw it as round ends at whatever height the control
    /// lays out to.
    public const double Capsule = 1000;

    public static CornerRadius Window(double def) => Pick(def, DewWindow);

    public static CornerRadius Card(double def) => Pick(def, DewCard);

    public static CornerRadius Menu(double def) => Pick(def, DewMenu);

    public static CornerRadius Row(double def) => Pick(def, DewRow);

    /// A launcher result row, DewResultInset in from the panel's edge: 이슬 keeps its corner concentric with the panel's.
    public static CornerRadius ResultRow(double def) => Pick(def, DewWindow - DewResultInset);

    /// 이슬: how far a launcher result row sits in from the panel's edge (Row's margin).
    public const double DewResultInset = 8;

    public static CornerRadius Key(double def) => Pick(def, DewKey);

    /// A control `height` tall: 이슬 makes it a capsule up to CapsuleMax and gives a taller one a card's corner.
    public static CornerRadius Control(double def, double height) => Pick(def, height <= CapsuleMax ? height / 2 : DewCard);

    /// A control whose height comes from its content (padding, a line of text): 이슬 makes it a capsule.
    public static CornerRadius Control(double def) => Pick(def, Capsule);

    /// A control whose height comes from words that may wrap (a toast): 이슬 makes it a capsule while it is one line
    /// (CapsuleMax or less) and gives it a card's corner once it wraps, never a stadium; the default style keeps `def`.
    /// Followed as its height changes and on a style switch (SmoothBorder.Role).
    public static void Fit(SmoothBorder b, double def)
    {
        b.Role = () => Control(def, b.ActualHeight);
        b.SizeChanged += (_, e) =>
        {
            if (e.HeightChanged) b.CornerRadius = Control(def, b.ActualHeight);
        };
    }

    /// Only the top corners of `r` (a picture on top of a card, the card's own corners below).
    public static CornerRadius Top(CornerRadius r) => new(r.TopLeft, r.TopRight, 0, 0);

    /// `r` grown by `by` on every corner: a ring drawn round a shape, `by` out from its edge.
    public static CornerRadius Grown(CornerRadius r, double by) => new(r.TopLeft + by, r.TopRight + by, r.BottomRight + by, r.BottomLeft + by);

    private static CornerRadius Pick(double def, double dew) => new(UiStyle.Dew ? dew : def);
}
