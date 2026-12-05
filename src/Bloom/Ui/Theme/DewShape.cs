using System.Collections.Generic;

namespace Bloom.Ui;

/// A 이슬 glass window's pieces at its current size, and the scale they were laid out at (DPI × Bloom's 크기), which
/// the rims, lines and shadows follow. A window gives its pieces as a `Func<int, int, bool, DewShape>`: its width and
/// height in px and whether it is maximized (square, no shadow's reach).
internal sealed record DewShape(IReadOnlyList<GlassPiece> Pieces, float Scale)
{
    /// One piece filling the window, 이슬's window radius at `scale`; square when maximized.
    public static DewShape Whole(int width, int height, bool zoomed, float scale) =>
        new([new GlassPiece(0, 0, width, height, zoomed ? 0 : (float)Radii.DewWindow * scale)], scale);
}
