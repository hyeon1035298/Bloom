using System;

namespace Bloom.Ocr;

/// What a click on the frozen screen picks: a window, as much of it as the screens show, or a whole monitor (no window).
internal readonly record struct AreaTarget(ScreenRect Box, IntPtr Window = default)
{
    public bool Whole => Window == IntPtr.Zero;
}
