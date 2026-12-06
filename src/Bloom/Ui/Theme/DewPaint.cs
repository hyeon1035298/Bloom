using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The glass's look drawn in WPF, where the glass's own window (DewChrome) does not draw it: a window's pieces when no
/// glass could be made (DewFill.Solid: the theme's solid colour inside the rim; the region cuts off anything outside), and
/// the cards that are windows of their own drawn by WPF (notices, the timer card: DewCard).
internal static class DewPaint
{
    /// The rim: 1 px inside the piece, bright at the top, through DewLook.RimMidAt, faint at the bottom.
    public static Brush Rim(bool dark)
    {
        var look = DewLook.For(dark);
        var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        rim.GradientStops.Add(new GradientStop(look.RimTop, 0));
        rim.GradientStops.Add(new GradientStop(look.RimMid, DewLook.RimMidAt));
        rim.GradientStops.Add(new GradientStop(look.RimBottom, 1));
        rim.Freeze();
        return rim;
    }

    /// The dark outer line, as a brush.
    public static Brush Edge(bool dark)
    {
        var edge = new SolidColorBrush(DewLook.For(dark).Edge);
        edge.Freeze();
        return edge;
    }

    /// A piece's own surface as `fill` leaves it to the window: clear over the glass's chrome, or the solid colour
    /// inside the rim at `radius` (dip).
    public static void Piece(SmoothBorder piece, DewFill fill, double radius)
    {
        if (fill == DewFill.None)
        {
            piece.Background = Brushes.Transparent;
            piece.BorderBrush = null;
            piece.BorderThickness = new Thickness(0);
            return;
        }
        piece.Background = Theme.P.Solid;
        piece.BorderBrush = Rim(Theme.P.Dark);
        piece.BorderThickness = new Thickness(1);
        piece.CornerRadius = new CornerRadius(radius);
    }

    /// A surface under pieces of its own (이슬's launcher frame under its capsule and panel): no line, square.
    public static void Bare(SmoothBorder piece)
    {
        piece.BorderBrush = null;
        piece.BorderThickness = new Thickness(0);
        piece.CornerRadius = new CornerRadius(0);
    }
}
