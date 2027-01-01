using System.Windows;

namespace Bloom.Ui;

/// What is pressed on a window's frame as a piece of clear glass floating there, in a style that has it so (GlassLook.Piece).
internal static class FramePiece
{
    /// The width of the line inside its edge.
    private const double Line = 1;

    /// Whether the style shown has them.
    public static bool Are => GlassLook.Window(Theme.P.Dark).Piece is not null;

    /// Dresses `b`, `over`: as under the pointer. False: the style has no such pieces, and `b` is left without anything of one.
    public static bool Dress(SmoothBorder b, bool over = false)
    {
        var p = Theme.P;
        if (GlassLook.Window(p.Dark).Piece is not { } piece)
        {
            if (!ReferenceEquals(b.BorderBrush, p.PieceRim)) return false;
            (b.BorderBrush, b.BorderThickness, b.TopLine) = (null, default, null);
            b.Unlift();
            return false;
        }
        b.Background = over ? p.PieceOver : p.Piece;
        (b.BorderBrush, b.BorderThickness, b.TopLine) = (p.PieceRim, new Thickness(Line), p.PieceLight);
        b.LiftSoft(piece.Shadow, seenThrough: true);
        return true;
    }
}
