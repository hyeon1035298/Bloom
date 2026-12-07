using System;
using System.Windows;

namespace Bloom.Ui;

/// A card that is a window of its own, drawn by WPF over a see-through window (the notices, the timer card), in both
/// styles: a glass menu's look (MenuCard.Paint: the frost opaque, since such a window has no backdrop to blur, the rim
/// just inside its edge and the dark line just outside it) and a soft tinted shadow drawn whole: the card's window gives
/// it the room it needs past the margins it has (Extra) and moves back by as much, so the cards sit where they always
/// did.
internal static class DewCard
{
    /// `card` in that look now and again on a change of theme while it is open (SmoothBorder.Look).
    public static void Follow(SmoothBorder card) => card.Look = Dress;

    /// The shadow (dip): a window's not in use at its darkness (DewLook.Idle), as short as the floating capsule's, so
    /// the room round a card stays small (what is under that room gets no clicks where the shadow shows).
    private const float Drop = 6, Blur = 18;

    private static readonly DewShadow[] DarkShadow = [DewLook.Dark.Idle[0] with { OffsetY = Drop, Blur = Blur }], LightShadow = [DewLook.Light.Idle[0] with { OffsetY = Drop, Blur = Blur }];

    /// How far the shadow shows past a card, on any side (dip, in the card's own scale).
    private static readonly double Reach = Math.Ceiling(ShadowPicture.Reach(DarkShadow[0]));

    /// How much more room than `has` (the margin a card's window keeps round it, dip) the shadow needs on a side.
    public static double Extra(double has) => Math.Max(0, Reach - has);

    private static void Dress(SmoothBorder card)
    {
        MenuCard.Paint(card);
        card.BorderThickness = new Thickness(1);
        card.LiftDew(Theme.P.Dark ? DarkShadow : LightShadow);
    }
}
