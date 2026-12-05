using System;
using System.Windows;

namespace Bloom.Ui;

/// A card that is a window of its own, drawn by WPF over a see-through window (the notices, the timer card), in 이슬:
/// a glass menu's look (MenuCard.Paint: the frost opaque, since such a window has no backdrop to blur, the rim just
/// inside its edge and the dark line just outside it) and a soft tinted shadow drawn whole: the card's window gives it
/// the room it needs past the margins it has (Extra) and moves back by as much, so the cards sit where they always
/// did. The default style's cards are left exactly as they were built.
internal static class DewCard
{
    /// `card` in the style shown now and again on a switch of style while it is open (SmoothBorder.Look): 이슬's look,
    /// or the fill and line it was built with and the default style's shadow (`blur`, `depth`, `opacity`).
    public static void Follow(SmoothBorder card, double blur, double depth, double opacity)
    {
        var fill = card.Background;
        var line = card.BorderBrush;
        var thickness = card.BorderThickness;
        card.Look = c =>
        {
            if (Dress(c)) return;
            c.Background = fill;
            c.BorderBrush = line;
            c.BorderThickness = thickness;
            c.OuterLine = null;
            c.Lift(blur, depth, opacity);
        };
    }

    /// The shadow (dip): a window's not in use at its darkness (DewLook.Idle), as short as the floating capsule's, so
    /// the room round a card stays small (what is under that room gets no clicks where the shadow shows).
    private const float Drop = 6, Blur = 18;

    private static readonly DewShadow[] DarkShadow = [DewLook.Dark.Idle[0] with { OffsetY = Drop, Blur = Blur }], LightShadow = [DewLook.Light.Idle[0] with { OffsetY = Drop, Blur = Blur }];

    /// How far the shadow shows past a card, on any side (dip, in the card's own scale).
    private static readonly double Reach = Math.Ceiling(ShadowPicture.Reach(DarkShadow[0]));

    /// How much more room than `has` (the margin a card's window keeps round it, dip) 이슬's shadow needs on a side;
    /// none in the default style, whose windows stay the size they were.
    public static double Extra(double has) => UiStyle.Dew ? Math.Max(0, Reach - has) : 0;

    /// `card` in 이슬's look when 이슬 is on; true if it was dressed (the caller then skips its own look).
    private static bool Dress(SmoothBorder card)
    {
        if (!UiStyle.Dew) return false;
        MenuCard.Paint(card);
        card.BorderThickness = new Thickness(1);
        card.LiftDew(Theme.P.Dark ? DarkShadow : LightShadow);
        return true;
    }
}
