using System.Windows;

namespace Bloom.Ui;

/// The card inside a popup menu or dropdown list: the popup fill and line, rounded, with a margin for the shadow
/// (a popup is a window of its own, so the shadow has to fit inside it) and Bloom's scale applied to it.
internal static class MenuCard
{
    /// `width`: a fixed width; NaN leaves it to the content and `minWidth`.
    public static SmoothBorder Make(UIElement child, Thickness padding, double minWidth = 0, double width = double.NaN)
    {
        var card = new SmoothBorder
        {
            BorderThickness = new Thickness(1),
            Role = () => Radii.Menu(12),
            Look = Paint,
            Padding = padding,
            MinWidth = minWidth,
            Width = width,
            Margin = new Thickness(14, 4, 14, 20), // room for the shadow inside the popup
            Child = child,
        };
        card.LiftMenu();
        card.LayoutTransform = Theme.Zoom; // a popup is a window of its own: Bloom's scale reaches it this way
        return card;
    }

    /// The style a menu kept closed meanwhile has now, as it opens (a closed popup is in no window Restyles walks).
    public static void Open(SmoothBorder card) => card.Restyle();

    /// A menu's fill and edge. 이슬: a glass menu, its frost nearly opaque (a popup has no backdrop to blur), a line
    /// just inside its edge bright along the top, and a dark line just outside it. Also the 더보기 panel's.
    public static void Paint(SmoothBorder card)
    {
        var p = Theme.P;
        bool dew = UiStyle.Dew;
        card.Background = dew ? p.Dew.Menu : p.Popup;
        card.BorderBrush = dew ? p.Dew.Rim : p.PopupLine;
        card.OuterLine = dew ? p.Dew.Outer : null;
    }
}
