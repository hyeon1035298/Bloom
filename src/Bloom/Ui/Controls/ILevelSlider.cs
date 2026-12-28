using System;

namespace Bloom.Ui;

/// A level from 0 to 100 on a line with a handle, for what shows and sets one whichever way the line runs (VolumeLevel):
/// lying (WideSlider) or upright (UprightSlider).
internal interface ILevelSlider
{
    int Level { get; set; }

    /// Every change made by hand, and once after it: as the handle is let go.
    event Action<int>? Moved;
    event Action? Settled;
}
