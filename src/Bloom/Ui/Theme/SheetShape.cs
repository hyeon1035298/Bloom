namespace Bloom.Ui;

/// A glass window's one sheet at its current size, in physical pixels: a rounded rectangle filling the window, and the
/// scale it was laid out at (DPI × Bloom's 크기), which the rim, line and shadows follow. A window gives its sheet as a
/// `Func<int, int, bool, SheetShape>`: its width and height in px and whether it is maximized (square, no shadow's reach).
internal readonly record struct SheetShape(float Width, float Height, float Radius, float Scale)
{
    /// The window filled, `radius` (dip) at `scale`; square when maximized.
    public static SheetShape Whole(int width, int height, bool zoomed, float scale, double radius) =>
        new(width, height, zoomed ? 0 : (float)radius * scale, scale);
}
