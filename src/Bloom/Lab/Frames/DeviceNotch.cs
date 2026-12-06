namespace Bloom.Lab;

/// A laptop's camera housing inside the screen, in points: `Top` is its distance below the screen's top edge (0 hangs
/// from the edge as a notch, its top corners square; above 0 it floats as a capsule). `BottomRadius` rounds the lower
/// corners, `Dot` is the camera's diameter.
internal sealed record DeviceNotch(double Width, double Height, double Top, double BottomRadius, double Dot);
