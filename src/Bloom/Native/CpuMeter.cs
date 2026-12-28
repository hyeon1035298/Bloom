using System;

namespace Bloom.Native;

/// How busy the processor is, from one asking to the next. Windows announces it nowhere: whoever shows it asks once a second
/// or so, and only while it is seen.
internal sealed class CpuMeter
{
    private (long Idle, long All) before = Now();

    private static (long Idle, long All) Now()
    {
        _ = Win32.GetSystemTimes(out long idle, out long kernel, out long user);
        return (idle, kernel + user); // the kernel's time has the idle time in it
    }

    /// Per cent since the last asking; null when that was too short ago to say.
    public double? Percent()
    {
        var now = Now();
        double? busy = Busy(before, now);
        if (busy is not null) before = now;
        return busy;
    }

    /// The counters of different cores are not read at one moment: the idle time can seem to pass faster than time does.
    internal static double? Busy((long Idle, long All) before, (long Idle, long All) now)
    {
        long all = now.All - before.All;
        return all <= 0 ? null : (all - Math.Clamp(now.Idle - before.Idle, 0, all)) * 100.0 / all;
    }
}
