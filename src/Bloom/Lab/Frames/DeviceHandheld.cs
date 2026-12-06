using System.Collections.Generic;

namespace Bloom.Lab;

/// A phone, tablet or watch as measured: case and active display in millimetres, scaled to points by
/// screen width / `ActiveWidth`. The case corner profile is a `FrameCorner` in millimetres too. `ScreenCorner` is the
/// display's own profile when published; without it the screen outline is the case outline pulled in to the active area.
internal sealed record DeviceHandheld(
    double CaseWidth,
    double CaseHeight,
    double ActiveWidth,
    double ActiveHeight,
    FrameCorner CaseCorner,
    FrameCorner? ScreenCorner,
    double GlassInset,
    DeviceCutout? Cutout,
    IReadOnlyList<DeviceButton> Buttons,
    DeviceFinish Finish);
