namespace Bloom.Ui;

/// What a glass window paints in its pieces itself, as DewGlass.Apply leaves it: nothing (the glass's own window draws
/// the fill, rim, line and shadow), or the theme's solid colour with the rim (no glass could be made: DewPaint).
internal enum DewFill
{
    None,
    Solid,
}
