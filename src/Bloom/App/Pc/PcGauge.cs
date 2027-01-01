using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Native;

namespace Bloom.App;

/// One thing the PC tells on the home: a number, how full that is (`Share`; null: it is of nothing), and what there is to
/// say of it. `Sign`: the glyph before its name; '\0': none.
internal sealed record PcGauge(string Name, string Number, string Unit, double? Share = null, string Words = "", char Sign = '\0')
{
    private const string NotRead = "–";

    /// Whether a part only tells something: there is nothing to do with it, and the keyboard passes it over.
    public static bool Tells(PcPart part) => part == PcPart.Load || part == PcPart.NetworkSpeed || part == PcPart.Storage || part == PcPart.Battery;

    /// What such a part tells now; empty: nothing, for the reason None says.
    public static List<PcGauge> Of(PcPart part, PcState pc) =>
        part == PcPart.Load ? Load(pc)
        : part == PcPart.Storage ? Storage(pc)
        : part == PcPart.Battery ? [.. PcBattery.All(pc).Select(battery => new PcGauge(battery.Name, $"{battery.Percent}", "%", battery.Percent / 100.0, Sign: part.Glyph))]
        : Speed(pc.Traffic);

    public static string None(PcPart part, PcState pc) => part == PcPart.Battery ? PcBattery.None(pc) : part == PcPart.NetworkSpeed ? PcWords.NotConnected : PcWords.Checking;

    private static List<PcGauge> Load(PcState pc)
    {
        const double Gigabyte = 1L << 30;
        static PcGauge Percent(string name, double? share, string words) => new(name, share is { } part ? $"{100 * part:0}" : NotRead, "%", share ?? 0, words);
        var memory = pc.Memory is { Total: > 0 } read ? read : ((ulong Total, ulong Free)?)null;
        double used = memory is { } m ? m.Total - ulong.Min(m.Free, m.Total) : 0;
        return
        [
            Percent("CPU", pc.Cpu / 100, Tr($"스레드 {Environment.ProcessorCount}개", $"{Environment.ProcessorCount} threads")),
            Percent(Tr("메모리", "Memory"), memory is { } all ? used / all.Total : null, memory is { } of ? $"{used / Gigabyte:0.0} / {of.Total / Gigabyte:0} GB" : ""),
        ];
    }

    private static List<PcGauge> Storage(PcState pc) => [.. (pc.Drives ?? []).Select(drive =>
    {
        string letter = drive.Root.TrimEnd('\\');
        double used = drive.Total > 0 ? 1 - (double)drive.Free / drive.Total : 0;
        return new PcGauge(drive.Label.Length > 0 ? $"{drive.Label} ({letter})" : letter, $"{100 * used:0}", "%", used, PcWords.Free(drive), PcPart.Storage.Glyph);
    })];

    private static List<PcGauge> Speed(PcTraffic? traffic)
    {
        const char Down = '\uE74B', Up = '\uE74A';
        if (traffic is { State: TrafficState.Offline }) return [];
        PcGauge Of(string name, double? bits, char sign) => new(name, bits is { } now ? PcWords.Megabits(now) : NotRead, "Mbps", Sign: sign);
        var known = traffic is { State: TrafficState.Known } ? traffic : null;
        return [Of(Tr("내려받기", "Download"), known?.Down, Down), Of(Tr("올리기", "Upload"), known?.Up, Up)];
    }
}
