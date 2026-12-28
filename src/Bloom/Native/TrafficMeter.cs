using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bloom.Native;

internal enum TrafficState
{
    /// No connection to the internet is in use.
    Offline,
    /// The connection was counted for the first time: the next reading has its speed.
    Counting,
    Known,
}

/// What the PC receives and sends, in bits per second.
internal sealed record PcTraffic(TrafficState State, double Down = 0, double Up = 0);

/// How fast the connection the PC is on the internet by receives and sends, from one asking to the next. Windows announces
/// it nowhere: whoever shows it asks once a second or so, and only while it is seen.
internal sealed class TrafficMeter
{
    /// What an adapter has moved since it came up, in bytes.
    internal readonly record struct Count(Guid Adapter, ulong Down, ulong Up);

    private (long At, Count Count)? before;

    public PcTraffic Read()
    {
        var last = before;
        before = null;
        if (NetworkProfiles.Internet() is not { } adapter || Now(adapter) is not { } count) return new PcTraffic(TrafficState.Offline);
        long at = Stopwatch.GetTimestamp();
        before = (at, count);
        return last is { } then ? Since(then.Count, count, Stopwatch.GetElapsedTime(then.At, at).TotalSeconds) : new PcTraffic(TrafficState.Counting);
    }

    /// Counting begins anew with another adapter, and with one that was reset.
    internal static PcTraffic Since(Count before, Count now, double seconds) =>
        now.Adapter != before.Adapter || now.Down < before.Down || now.Up < before.Up || seconds <= 0
            ? new PcTraffic(TrafficState.Counting)
            : new PcTraffic(TrafficState.Known, (now.Down - before.Down) * 8 / seconds, (now.Up - before.Up) * 8 / seconds);

    private static Count? Now(Guid adapter)
    {
        var row = new InterfaceRow();
        return ConvertInterfaceGuidToLuid(adapter, out row.Luid) == 0 && GetIfEntry2(ref row) == 0 ? new Count(adapter, row.InOctets, row.OutOctets) : null;
    }

    /// MIB_IF_ROW2, of which only these are read.
    [StructLayout(LayoutKind.Explicit, Size = 1352)]
    private struct InterfaceRow
    {
        [FieldOffset(0)] public ulong Luid;
        [FieldOffset(1208)] public ulong InOctets;
        [FieldOffset(1280)] public ulong OutOctets;
    }

    [DllImport("iphlpapi.dll")] private static extern int ConvertInterfaceGuidToLuid(in Guid adapter, out ulong luid);
    [DllImport("iphlpapi.dll")] private static extern int GetIfEntry2(ref InterfaceRow row);
}
