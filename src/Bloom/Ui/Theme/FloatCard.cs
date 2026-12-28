using System;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// A card that is a window of its own, drawn by WPF over a see-through window (the notices, the timer card): the window's
/// ground, solid as such a window has no backdrop to blur, the glass's rim just inside its edge and a notice's shadow
/// (GlassLook.Notice), short so the room round a card stays small (what is under that room gets no clicks where the shadow
/// shows). The card's window gives the shadow the room it needs past the margins it has (Extra) and moves back by as much.
internal static class FloatCard
{
    /// `card` in that look now and again on a change of theme while it is open (SmoothBorder.Look).
    public static void Follow(SmoothBorder card) => card.Look = Dress;

    /// How far the shadow shows past a card, on any side (dip, in the card's own scale), in whichever look reaches furthest.
    private static readonly double Reach = Math.Ceiling(GlassLook.All.SelectMany(look => look.Notice).Max(shadow => ShadowPicture.Reach(shadow)));

    /// How much more room than `has` (the margin a card's window keeps round it, dip) the shadow needs on a side.
    public static double Extra(double has) => Math.Max(0, Reach - has);

    private static void Dress(SmoothBorder card)
    {
        card.Background = Theme.P.Solid;
        card.BorderBrush = Theme.P.MenuRim;
        card.BorderThickness = new Thickness(1);
        card.LiftSoft(GlassLook.Window(Theme.P.Dark).Notice);
    }

    /// A few words shown over a window for a moment (SmoothBorder.Look): the popup's plain fill and line.
    public static void Toast(SmoothBorder card)
    {
        card.Background = Theme.P.Popup;
        card.BorderBrush = Theme.P.PopupLine;
    }
}
