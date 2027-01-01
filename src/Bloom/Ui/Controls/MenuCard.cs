using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The card inside a popup menu or dropdown list: the glass menu's fill, rim and outer line, rounded, with a margin
/// for its shadow (a popup is a window of its own, so the shadow has to fit inside it) and Bloom's scale applied to it.
/// Both styles share this look as they share the glass; the corners stay each style's.
internal static class MenuCard
{
    /// How far a menu's rows sit in from the line round their card, at the sides and above the first and below the
    /// last.
    public const double Inset = 6;

    /// A card of rows (a menu, a dropdown's list, a picker): Inset above and below them; each row is given Inset at its
    /// sides as it is built.
    public static SmoothBorder Rows(UIElement child, double minWidth = 0, double width = double.NaN) => Make(child, new Thickness(0, Inset, 0, Inset), minWidth, width);

    /// `width`: a fixed width; NaN leaves it to the content and `minWidth`.
    public static SmoothBorder Make(UIElement child, Thickness padding, double minWidth = 0, double width = double.NaN)
    {
        var card = new SmoothBorder
        {
            BorderThickness = new Thickness(1),
            Role = () => Radii.Menu,
            Padding = padding,
            MinWidth = minWidth,
            Width = width,
            Child = child,
        };
        card.Look = c =>
        {
            Paint(c);
            Lift(c);
        };
        card.LayoutTransform = Theme.Zoom; // a popup is a window of its own: Bloom's scale reaches it this way
        return card;
    }

    /// The room a popup leaves round its card for the shadow (the shadow has to fit inside the popup's window):
    /// GlassLook.Menu's blur to the sides, its blur and offset below.
    private static readonly Thickness ShadowRoom = new(44, 26, 44, 62);

    /// The room a popup's offsets are worked out with: the short one the menus had before they took the glass's
    /// shadow. Windows places a popup by its card's own box, whatever room is round it, so the wider room moves no
    /// card by itself; an offset taken from the card's margin would (a menu at the mouse opened 44 px left of it and
    /// 26 px above). With this one a menu opens where it always has.
    public static Thickness Room { get; } = new(14, 4, 14, 20);

    /// `card`'s measured width as those offsets count it: its own and Room's on either side.
    public static double Wide(SmoothBorder card) => card.DesiredSize.Width - card.Margin.Left - card.Margin.Right + Room.Left + Room.Right;

    /// Gives `list`, which scrolls in `card`, up to `most` of height, and less where the screen the menu opens on has no
    /// room for that: a popup taller than its screen loses its last rows. `at`: what the menu belongs to; null: the mouse.
    public static void Fit(SmoothBorder card, ScrollViewer list, double most, FrameworkElement? at)
    {
        // Menus reuse their card. WPF may skip a still-valid ancestor when only
        // the rows changed, or the same infinite constraint is offered twice.
        var room = new Size(double.PositiveInfinity, double.PositiveInfinity);
        var rows = list.Content as StackPanel;
        rows?.Measure(room);
        void Measure(double limit)
        {
            list.MaxHeight = limit;
            for (FrameworkElement? part = list; part is not null && part != card; part = part.Parent as FrameworkElement)
                part.InvalidateMeasure();
            card.InvalidateMeasure();
            card.Measure(room);
        }
        Measure(most);
        if (OnMonitor.Tall(at) is { } screen && card.DesiredSize.Height > screen)
        {
            double past = (card.DesiredSize.Height - screen) / Theme.Scale;
            most = Math.Max(PickerSpace.Row, list.DesiredSize.Height - past);
        }
        double height = rows is null ? most : WholeRows(rows, most);
        if (height != list.MaxHeight) Measure(height);
    }

    /// End on a choice, not partway through its label or after the next section's heading.
    /// The measured children include their own spacing and any second lines.
    internal static double WholeRows(StackPanel rows, double limit)
    {
        double height = 0, end = 0;
        foreach (UIElement child in rows.Children)
        {
            height += child.DesiredSize.Height;
            if (height > limit) return end > 0 ? end : limit;
            if (child is Row) end = height;
        }
        return limit;
    }

    /// A popup card's shadow and the room for it, in the theme shown.
    private static void Lift(SmoothBorder card)
    {
        // the shadow is drawn in the card's scaled space, so its room grows with Bloom's scale (unscaled, a larger
        // scale cut the shadow off in a straight line)
        double k = Theme.Scale;
        card.Margin = new Thickness(ShadowRoom.Left * k, ShadowRoom.Top * k, ShadowRoom.Right * k, ShadowRoom.Bottom * k);
        card.LiftSoft(GlassLook.Window(Theme.P.Dark).Menu);
    }

    /// The style a menu kept closed meanwhile has now, as it opens (a closed popup is in no window Restyles walks).
    public static void Open(SmoothBorder card) => card.Restyle();

    /// A menu's fill and edge in both styles: a glass menu, its frost opaque (a popup has no backdrop to blur), a line
    /// just inside its edge bright along the top, and a dark line just outside it. Also the 더보기 panel's and the cards
    /// that are windows of their own (FloatCard).
    public static void Paint(SmoothBorder card)
    {
        var p = Theme.P;
        card.Background = p.Menu;
        card.BorderBrush = p.MenuRim;
        card.OuterLine = p.MenuOuter;
    }
}
