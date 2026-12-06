namespace Bloom.Lab;

/// A stand-mounted monitor seen from the front, in screen points: black bezel and metal edge on every side, the
/// stand below the case (`StandHeight` is the part under the case, `FootHeight` the foot's own height). Approximations.
internal sealed record DeviceMonitor(
    double Bezel,
    double Edge,
    double OuterCorner,
    double ScreenCorner,
    double StandWidth,
    double StandHeight,
    double FootHeight,
    double NeckWidth,
    double CameraDiameter,
    DeviceFinish Finish);
