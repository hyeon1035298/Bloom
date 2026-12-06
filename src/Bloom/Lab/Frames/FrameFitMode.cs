namespace Bloom.Lab;

/// How a picture fills a screen of another shape. Neither ever stretches it.
internal enum FrameFitMode
{
    /// Fills the screen, cropping what overflows.
    Cover,

    /// Shows the whole picture, leaving the screen's fill colour at the sides.
    Contain,
}
