using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.App;

/// This process's share of one core since Start, in cycles: the clock ticks Windows counts CPU time in are half as long
/// as a meter's frame, so work that runs on a timer is over- or undercounted by them.
internal sealed class CpuShare
{
    private const int CalibrationMs = 60;

    private static readonly double PerSecond = CyclesPerSecond();

    private readonly ulong cycles = Cycles();
    private readonly long started = Stopwatch.GetTimestamp();

    public static CpuShare Start() => new();

    /// Percent of one core.
    public double Percent => (Cycles() - cycles) / PerSecond / Stopwatch.GetElapsedTime(started).TotalSeconds * 100;

    /// What a thread that never rests takes in a second.
    private static double CyclesPerSecond()
    {
        double most = 0;
        var t = new Thread(() =>
        {
            for (int round = 0; round < 5; round++)
            {
                QueryThreadCycleTime(GetCurrentThread(), out ulong from);
                long at = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(at).TotalMilliseconds < CalibrationMs) { }
                QueryThreadCycleTime(GetCurrentThread(), out ulong to);
                most = Math.Max(most, (to - from) / Stopwatch.GetElapsedTime(at).TotalSeconds);
            }
        })
        { Priority = ThreadPriority.Highest };
        t.Start();
        t.Join();
        return most;
    }

    private static ulong Cycles()
    {
        QueryProcessCycleTime(GetCurrentProcess(), out ulong c);
        return c;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
}
