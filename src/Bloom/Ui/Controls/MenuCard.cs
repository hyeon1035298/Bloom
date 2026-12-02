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
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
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
}
