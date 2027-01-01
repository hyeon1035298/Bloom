using System.Collections.Generic;
using System.Linq;

namespace Bloom.App;

/// A battery that says how full it is, 0 to 100.
internal readonly record struct PcBattery(string Name, int Percent)
{
    /// The PC's own first, where it has one, then those of its Bluetooth devices.
    public static List<PcBattery> All(PcState pc)
    {
        var all = new List<PcBattery>();
        if (pc.Battery.Value is { } own) all.Add(new PcBattery(Tr("이 PC", "This PC"), own));
        all.AddRange((pc.PairedDevices ?? []).Where(d => d.Battery is not null).Select(d => new PcBattery(d.Name, d.Battery!.Value)));
        return all;
    }

    /// What stands in the place of an empty list.
    public static string None(PcState pc) => pc is { Battery.IsRead: true, PairedDevices: not null }
        ? Tr("배터리를 알려 주는 기기가 없습니다", "No devices report battery level")
        : PcWords.Checking;
}
