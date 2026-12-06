namespace Bloom.Lab;

/// A camera opening drawn above the screen content, in millimetres from the case's top-left corner: a capsule (a
/// Dynamic Island, `Lens` adds the camera in it) or, when width equals height, a plain dot in the bezel.
internal sealed record DeviceCutout(double CentreX, double CentreY, double Width, double Height, bool Lens = false);
