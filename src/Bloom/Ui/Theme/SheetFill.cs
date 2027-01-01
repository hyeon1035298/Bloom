namespace Bloom.Ui;

/// What a glass window paints of its sheet itself, as WindowGlass.Apply leaves it: nothing (the glass's own window draws
/// the fill, rim, line and shadow), or the theme's solid colour with the rim (no glass could be made: SheetPaint).
internal enum SheetFill
{
    None,
    Solid,
}
