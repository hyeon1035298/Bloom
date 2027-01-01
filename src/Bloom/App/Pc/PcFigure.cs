using Bloom.Native;

namespace Bloom.App;

/// A large number of a part, over what it is of.
internal readonly record struct PcFigure(string Number, string Unit, string Label)
{
    private const string NotRead = "–";

    public static PcFigure[] Load(double? cpu, (ulong Total, ulong Free)? memory)
    {
        double? used = memory is { Total: > 0 } m ? 100.0 * (m.Total - ulong.Min(m.Free, m.Total)) / m.Total : null;
        static string Whole(double? percent) => percent is { } value ? $"{value:0}" : NotRead;
        return [new PcFigure(Whole(cpu), "%", "CPU"), new PcFigure(Whole(used), "%", Tr("메모리", "Memory"))];
    }

    /// Null: the PC is on no network.
    public static PcFigure[]? Speed(PcTraffic? traffic)
    {
        if (traffic is { State: TrafficState.Offline }) return null;
        bool known = traffic is { State: TrafficState.Known };
        return
        [
            new PcFigure(known ? PcWords.Megabits(traffic!.Down) : NotRead, "", Tr("받기 Mbps", "Down, Mbps")),
            new PcFigure(known ? PcWords.Megabits(traffic!.Up) : NotRead, "", Tr("보내기", "Up")),
        ];
    }
}
