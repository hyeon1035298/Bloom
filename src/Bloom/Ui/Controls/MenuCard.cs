using System.Windows;

namespace Bloom.Ui;

/// The card inside a popup menu or dropdown list: the popup fill and line, rounded, with a margin for the shadow
/// (a popup is a window of its own, so the shadow has to fit inside it) and Bloom's scale applied to it.
internal static class MenuCard
{
    /// How far a menu's rows sit in from the line round their card, at the sides and above the first and below the
    /// last: 6, or in 이슬 what puts a row's corner concentric with the card's (the line is 1 px of that distance).
    public static double Inset => UiStyle.Dew ? Radii.DewMenu - Radii.DewRow - 1 : DefaultInset;

    private const double DefaultInset = 6;

    /// A card of rows (a menu, a dropdown's list, a picker): Inset above and below them, in the style shown now and
    /// again on a switch of style; each row is given Inset at its sides as it is built.
    public static SmoothBorder Rows(UIElement child, double minWidth = 0, double width = double.NaN) => Make(child, new Thickness(0, DefaultInset, 0, DefaultInset), minWidth, width, rows: true);

    /// `width`: a fixed width; NaN leaves it to the content and `minWidth`.
    public static SmoothBorder Make(UIElement child, Thickness padding, double minWidth = 0, double width = double.NaN, bool rows = false)
    {
        var card = new SmoothBorder
        {
            BorderThickness = new Thickness(1),
            Role = () => Radii.Menu(12),
            Padding = padding,
            MinWidth = minWidth,
            Width = width,
            Child = child,
        };
        card.Look = c =>
        {
            if (rows) c.Padding = new Thickness(0, Inset, 0, Inset);
            Paint(c);
            Lift(c);
        };
        card.LayoutTransform = Theme.Zoom; // a popup is a window of its own: Bloom's scale reaches it this way
        return card;
    }

    /// The room a popup leaves round its card for the shadow (the shadow has to fit inside the popup's window): the
    /// default style's short one, 이슬's longer one (DewLook.Menu: its blur to the sides, its blur and offset below).
    private static readonly Thickness DefaultRoom = new(14, 4, 14, 20), DewRoom = new(44, 26, 44, 62);

    /// The room a popup's offsets are worked out with, in every style: the default style's. Windows places a popup by
    /// its card's own box, whatever room is round it, so 이슬's wider room moves no card by itself; an offset taken
    /// from the card's margin would (a menu at the mouse opened 44 px left of it and 26 px above). With this one a
    /// menu opens where it always has.
    public static Thickness Room => DefaultRoom;

    /// `card`'s measured width as those offsets count it: its own and Room's on either side.
    public static double Wide(SmoothBorder card) => card.DesiredSize.Width - card.Margin.Left - card.Margin.Right + Room.Left + Room.Right;

    /// A popup card's shadow and the room for it, in the style shown.
    private static void Lift(SmoothBorder card)
    {
        if (UiStyle.Dew)
        {
            // the shadow is drawn in the card's scaled space, so its room grows with Bloom's scale (unscaled, a
            // larger scale cut the shadow off in a straight line)
            double k = Theme.Scale;
            card.Margin = new Thickness(DewRoom.Left * k, DewRoom.Top * k, DewRoom.Right * k, DewRoom.Bottom * k);
            card.LiftDew(DewLook.For(Theme.P.Dark).Menu);
            return;
        }
        card.Margin = DefaultRoom;
        card.LiftMenu();
    }

    /// The style a menu kept closed meanwhile has now, as it opens (a closed popup is in no window Restyles walks),
    /// its list's scroll bar too (set here and not as the card is built: a page of dropdowns builds no bars for it).
    public static void Open(SmoothBorder card)
    {
        card.Restyle();
        if (card.Child is System.Windows.Controls.ScrollViewer list) ThinThumb.Menu(list);
    }

    /// A menu's fill and edge. 이슬: a glass menu, its frost opaque (a popup has no backdrop to blur), a line just inside
    /// its edge bright along the top, and a dark line just outside it. Also the 더보기 panel's.
    public static void Paint(SmoothBorder card)
    {
        var p = Theme.P;
        bool dew = UiStyle.Dew;
        card.Background = dew ? p.Dew.Menu : p.Popup;
        card.BorderBrush = dew ? p.Dew.Rim : p.PopupLine;
        card.OuterLine = dew ? p.Dew.Outer : null;
    }
}
