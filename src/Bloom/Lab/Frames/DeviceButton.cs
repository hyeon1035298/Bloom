namespace Bloom.Lab;

/// A side or top button, all in millimetres: `Centre` is measured from the top for the left and right edges and from the
/// left for the top edge, `Protrusion` is how far it stands out of the case (counted in the frame's bounds). `Knurled`
/// draws grip ridges (a watch crown).
internal sealed record DeviceButton(DeviceButtonSide Side, double Centre, double Length, double Protrusion, bool Knurled = false);
