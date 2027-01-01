using System;

namespace Bloom.Ui;

/// How high the rows of the system view's sheets are: a volume, an output device, a switch and an action. They go by the
/// height the list has (Row.HeightIn), so that five volumes, four devices, the switches and the actions stand on one screen
/// of the usual launcher, and come closer together on a shorter one before anything has to scroll.
internal readonly record struct SystemDensity(double Volume, double Device, double Switch, double Action)
{
    private static readonly SystemDensity Roomy = new(56, 61, 46, 39), Tight = new(42, 44, 36, 34);

    /// The list's height the roomy rows fill, and the one the tight ones do.
    private const double RoomyFrom = 525, TightUnder = 447;

    /// Whole dips, never more than there is room for.
    public static SystemDensity At(double list)
    {
        double part = Math.Clamp((list - TightUnder) / (RoomyFrom - TightUnder), 0, 1);
        double Between(double tight, double roomy) => Math.Floor(tight + (roomy - tight) * part);
        return new(Between(Tight.Volume, Roomy.Volume), Between(Tight.Device, Roomy.Device), Between(Tight.Switch, Roomy.Switch), Between(Tight.Action, Roomy.Action));
    }
}
