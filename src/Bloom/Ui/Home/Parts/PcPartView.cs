using System.Windows;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// One of the PC's parts in the system window, as high there as it says itself (on the home: PcLevelView, PcTileView and
/// the others of PartViews).
internal abstract class PcPartView(PcPart part, PcState pc) : PcView(part, pc)
{
    /// A part that is no row of the window (PcRow) and no upright line.
    public static PcPartView Of(PcPart part, PcState pc) =>
        part.Shape == PcPartShape.Key ? new PcKeyView(part, pc)
        : part == PcPart.Mixer ? new PcMixerView(pc)
        : part == PcPart.Storage ? new PcStorageView(pc)
        : part == PcPart.Battery ? new PcBatteryView(pc)
        : part == PcPart.Power ? new PcPowerView(pc)
        : new PcFiguresView(part, pc);

    /// The room over and under what is seen of it, within its own height.
    protected abstract (double Over, double Under) Free { get; }

    /// The margin that leaves `free` round what is seen of it.
    public Thickness Within(double free) => new(free, free - Free.Over, free, free - Free.Under);

    /// What it shows can be another height by itself now: what holds it is laid out anew.
    protected void Regrow()
    {
        for (DependencyObject? at = this; at is UIElement element; at = VisualTreeHelper.GetParent(at)) element.InvalidateMeasure();
    }
}
