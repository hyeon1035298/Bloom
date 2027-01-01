using System.Windows;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// What a part of the PC (PcPart) looks like in a home block of its own.
internal static class PartViews
{
    /// How many things of its kind there are, where the block's size goes by that: monitors, devices, drives.
    public static int Count(PcPart part, PcState pc) =>
        part.Shape == PcPartShape.Fader ? PcLevelView.Count(part, pc)
        : part == PcPart.Output ? pc.Outputs?.Count ?? 0
        : PcGauge.Tells(part) ? PcGauge.Of(part, pc).Count
        : 0;

    /// The heights it has a design for, with `count` things, where the words of a block are `wide` across.
    public static HomeSpec Size(PcPart part, double wide, int count) =>
        part.Shape == PcPartShape.Fader ? PcLevelView.Size(wide, count)
        : part == PcPart.Output ? PcDevicesView.Size(count)
        : part == PcPart.Mixer ? PcMixView.Size
        : part == PcPart.Power ? PcLeaveView.Size(wide)
        : PcGauge.Tells(part) ? PcGaugesView.Size(part, count)
        : PcTileView.Size;

    /// One that something is done with, on a plate as large as `plate`.
    public static PcView Of(PcPart part, PcState pc, Size plate) =>
        part.Shape == PcPartShape.Fader ? new PcLevelView(part, pc)
        : part == PcPart.Output && PcDevicesView.Lists(plate.Height, Count(part, pc)) ? new PcDevicesView(pc)
        : part == PcPart.Mixer ? new PcMixView(pc)
        : part == PcPart.Power ? new PcLeaveView(pc)
        : new PcTileView(part, pc, PcTileView.OnPlate(plate), plate.Height);
}
