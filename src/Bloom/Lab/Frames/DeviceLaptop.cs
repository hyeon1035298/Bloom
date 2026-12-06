namespace Bloom.Lab;

/// A laptop seen from the front, in screen points. `Bezel*` are the black bezel widths, `Edge` the metal rim round the
/// glass, the corner radii are the lid's (hinge side tighter) and the screen's (`ScreenBottomCorner` 0 = square).
/// Visual approximations, not measured hardware.
internal sealed record DeviceLaptop(
    double BezelSide,
    double BezelTop,
    double BezelBottom,
    double Edge,
    double LidCorner,
    double ScreenTopCorner,
    double ScreenBottomCorner,
    DeviceNotch Notch,
    double BaseOverhang,
    double BaseHeight,
    DeviceFinish Finish);
