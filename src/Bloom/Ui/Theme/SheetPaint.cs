using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The glass's look drawn in WPF, where the glass's own window (GlassSheet) does not draw it: a window's sheet when no
/// glass could be made (SheetFill.Solid: the theme's solid colour inside the rim; the region cuts off anything outside).
internal static class SheetPaint
{
    /// QA: a window is drawn without its ground, so that its picture can be laid over a blurred screen, as on the glass.
    private static readonly bool Clear = Environment.GetEnvironmentVariable("BLOOM_QA_CLEAR") == "1";

    /// The ground of a window whose sheet no glass draws.
    public static Brush Ground => Clear ? Brushes.Transparent : Theme.P.Solid;

    /// The rim: 1 px inside the sheet, in the stops of the look shown.
    public static Brush Rim(bool dark) => Gradient(GlassLook.Window(dark));

    /// A window's own surface as `fill` leaves it to the window: clear over the glass's chrome, or the solid colour
    /// inside the rim at `radius` (dip).
    public static void Piece(SmoothBorder piece, SheetFill fill, double radius)
    {
        if (fill == SheetFill.None)
        {
            piece.Background = Brushes.Transparent;
            piece.BorderBrush = null;
            piece.BorderThickness = new Thickness(0);
            return;
        }
        piece.Background = Ground;
        piece.BorderBrush = Rim(Theme.P.Dark);
        piece.BorderThickness = new Thickness(1);
        piece.CornerRadius = new CornerRadius(radius);
    }

    private static LinearGradientBrush Gradient(GlassLook look)
    {
        var b = new LinearGradientBrush { StartPoint = look.RimFrom, EndPoint = look.RimTo };
        foreach (var s in look.Rim) b.GradientStops.Add(new GradientStop(s.Color, s.At));
        b.Freeze();
        return b;
    }
}
