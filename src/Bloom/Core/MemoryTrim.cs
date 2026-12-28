using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Bloom.Native;

namespace Bloom.Core;

/// Explicit memory diagnostics and cleanup after the start and unusually large operations. Normal hidden/idle
/// periods leave collection to the runtime: forced compacting GC also pauses drawing and keyboard hooks.
internal static class MemoryTrim
{
    private static int running;
    private static int count;

    /// How many trims have run (SummonTrace: an opening after one pages back what it touches).
    public static int Count => Volatile.Read(ref count);

    /// Explicit cold-memory diagnostics only. Trimming the working set pages out the prewarmed launcher too.
    public static void Now()
    {
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, true, true);
        using var me = Process.GetCurrentProcess();
        Win32.SetProcessWorkingSetSize(me.Handle, new IntPtr(-1), new IntPtr(-1));
        Interlocked.Increment(ref count);
    }

    // ── one collection after big work ───────────────────────────────────────────────────────────
    // A blocking GC pauses the Win key hook and drawing. Only consider one after a job, when enough
    // unused space or growth is still visible. Let finalizers release pictures; never trim the working set.

    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1), QuietFor = TimeSpan.FromMinutes(1), AtMostEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan UnderPressure = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan HoldsAtMost = TimeSpan.FromMinutes(10); // a window that stays open, a PC at work all day
    private static readonly TimeSpan CpuSample = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan SlabAge = TimeSpan.FromMilliseconds(2250);
    private const long NativeRefill = 2 * MiB;
    private const double BusyCpu = 0.25; // the share of all cores in use above which it waits
    private const long MiB = 1024 * 1024, StartupHeap = 16 * MiB, WorthCollecting = 12 * MiB, LargeGrowth = 24 * MiB, HighCommit = 160 * MiB;

    private static readonly object gate = new();
    private static Timer? check; // runs only while a big job waits for its collection
    private static string? asked; // that job
    private static int jobs;
    private static long pictureBytes; // estimates of native pictures released since the last full collection
    private static int generation;
    private static DateTime due;
    private static readonly HashSet<string> told = new(); // what it waited for, logged once a job
    private static DateTime last = DateTime.MinValue;
    private static DateTime waiting; // when the job now waiting first asked
    private static Func<bool>? startupBusy; // non-null until the one startup collection
    private static bool launcherUsed, firstUsePending;

    /// Coalesce a burst of jobs without postponing a pending check on every refresh.
    public static void AfterBigWork(string what, long releasedPictures = 0)
    {
        lock (gate)
        {
            var now = DateTime.UtcNow;
            if (asked is null) waiting = now;
            if (asked is null || due > now + CheckEvery) Schedule(CheckEvery);
            asked = what;
            jobs++;
            int full = GC.CollectionCount(2);
            if (generation != full) pictureBytes = 0;
            generation = full;
            pictureBytes = Math.Min(LargeGrowth, pictureBytes + Math.Clamp(releasedPictures, 0, LargeGrowth));
        }
    }

    /// What a start leaves behind sits below StartupHeap, where Interval sees nothing: collected once, whatever it is,
    /// and not counted against the hourly limit, so a big job soon after doesn't wait for this one.
    public static void AfterStart(Func<bool> busy)
    {
        lock (gate)
        {
            startupBusy = busy;
            AfterBigWork("start");
        }
    }

    /// Live home sources start on the first real opening, not in prewarm. Finish that part of startup
    /// once even if it leaves less than WorthCollecting, sharing a pending startup pass if possible.
    /// Unlike the initial collection this one counts against the cooldown when it runs separately.
    public static void AfterLauncher()
    {
        lock (gate)
        {
            if (!launcherUsed) launcherUsed = firstUsePending = true;
            AfterBigWork("launcher");
        }
    }

    private static void Schedule(TimeSpan delay)
    {
        due = DateTime.UtcNow + delay;
        check ??= new Timer(_ => Check());
        check.Change(delay, Timeout.InfiniteTimeSpan);
    }

    /// A hint, not a live-object measurement. Don't add overlapping estimates, or mistake a large
    /// but steady heap for garbage. Before the first full GC allow room for the launcher itself.
    internal static TimeSpan? Interval(long committed, long managed, long? afterFull, long pictures, ulong privateBytes, bool start = false)
    {
        long unused = committed - managed;
        long growth = managed - (afterFull ?? StartupHeap);
        long potential = Math.Max(pictures, Math.Max(unused, growth));
        if (potential < WorthCollecting) return start ? AtMostEvery : null;
        return potential >= LargeGrowth && privateBytes >= HighCommit ? UnderPressure : AtMostEvery;
    }

    private static void Check()
    {
        string? what;
        int job;
        long pictures;
        DateTime lastRun, since;
        bool start, firstUse;
        lock (gate)
        {
            (what, job, lastRun, since, start) = (asked, jobs, last, waiting, startupBusy is not null);
            firstUse = firstUsePending;
            // A slow first lookup can outlast the quiet minute. Use the existing retry and upper bound;
            // a stalled provider must not keep the launcher waiting forever.
            if (startupBusy is not null && DateTime.UtcNow - since < HoldsAtMost && startupBusy())
            {
                Schedule(CheckEvery);
                return;
            }
            pictures = generation == GC.CollectionCount(2) ? pictureBytes : 0;
        }
        if (what is null) return;
        var full = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        var interval = Interval(GC.GetGCMemoryInfo().TotalCommittedBytes, GC.GetTotalMemory(false),
            full.Index == 0 ? null : full.HeapSizeBytes - full.FragmentedBytes, pictures, Win32.PrivateBytes(), start || firstUse);
        var (wait, again) = interval is { } delay ? Waits(lastRun, DateTime.UtcNow - since, delay) : (null, TimeSpan.Zero);
        lock (gate)
        {
            if (job != jobs)
            {
                Schedule(CheckEvery); // a job finished while we sampled
                return;
            }
            if (wait is not null)
            {
                if (told.Add(wait.StartsWith("CPU", StringComparison.Ordinal) ? "CPU" : wait)) Log.Write($"memory trim after {what} waits: {wait}");
                Schedule(Max(again, TimeSpan.FromSeconds(5)));
                return;
            }
            if (interval is not null && Interlocked.Exchange(ref running, 1) == 1)
            {
                Schedule(CheckEvery);
                return;
            }
            asked = null;
            startupBusy = null;
            firstUsePending = false;
            pictureBytes = 0;
            told.Clear();
            if (interval is null) return;
            if (!start) last = DateTime.UtcNow;
        }
        // A blocking GC runs at the priority of the thread that starts it.
        new Thread(() =>
        {
            try
            {
                Collect(what);
            }
            catch (Exception e)
            {
                Log.Error("memory trim", e);
            }
            finally
            {
                Volatile.Write(ref running, 0);
            }
        })
        { IsBackground = true, Name = "memory trim", Priority = ThreadPriority.Highest }.Start();
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    /// What the collection still waits for and when to look again; null when nothing would feel it now.
    private static (string? wait, TimeSpan again) Waits(DateTime lastRun, TimeSpan waited, TimeSpan interval)
    {
        var since = DateTime.UtcNow - lastRun;
        if (since < interval) return ("a recent collection", interval - since);
        var idle = InputIdle();
        if (idle < QuietFor) return ("input", QuietFor - idle);
        // A pinned window or a busy PC can stop holding the normal hourly collection, never an early one. The quiet
        // minute above always holds: nobody is typing or pointing then.
        bool patient = waited < HoldsAtMost || since < AtMostEvery;
        if (patient && BloomWindowShown()) return ("a Bloom window on the screen", CheckEvery);
        double busy = patient ? CpuBusy() : 0;
        if (busy > BusyCpu) return ($"CPU {busy:P0}", CheckEvery);
        // Input or a new window during the CPU sample takes priority over cleanup.
        if (InputIdle() < QuietFor) return ("input", QuietFor);
        if (patient && BloomWindowShown()) return ("a Bloom window on the screen", CheckEvery);
        return (null, TimeSpan.Zero);
    }

    /// Aggressive also compacts the large object heap. Let the finalizers release native resources before
    /// asking Windows for unused heap pages. Keep the prepared window resident, unlike the diagnostic trim.
    private static void Collect(string what)
    {
        using var me = Process.GetCurrentProcess();
        long before = me.PrivateMemorySize64;
        var paused = GC.GetTotalPauseDuration();
        var clock = Stopwatch.StartNew();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        double pause = (GC.GetTotalPauseDuration() - paused).TotalMilliseconds;
        me.Refresh();
        Log.Write($"memory trim after {what}: threads stopped {pause:0} ms, private {before / 1048576.0:0} → {me.PrivateMemorySize64 / 1048576.0:0} MB, {clock.ElapsedMilliseconds} ms with the finalizers");
        FinishNative(me.PrivateMemorySize64);
    }

    // Tiering triggered by the cleanup itself can refill the JIT's slab cache just after the GC.
    // CoreCLR ages it on finalizer passes at least two seconds apart: rotate, then release.
    // No further GC. Only the cleanup worker waits, and activity cancels the rest of this pass.
    private static void FinishNative(long settled)
    {
        if (!Quiet()) return;
        Thread.Sleep(SlabAge);
        if (!Quiet()) return;
        if (Win32.PrivateBytes() >= (ulong)(settled + NativeRefill))
        {
            GC.WaitForPendingFinalizers();
            Thread.Sleep(SlabAge);
            if (!Quiet()) return;
            GC.WaitForPendingFinalizers();
        }
        if (Quiet()) Win32.OptimizeHeaps();

        static bool Quiet() => InputIdle() >= QuietFor && !BloomWindowShown();
    }

    /// How long since the last key or mouse input anywhere in the session.
    internal static TimeSpan InputIdle()
    {
        var info = new Win32.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<Win32.LASTINPUTINFO>() };
        return Win32.GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime)) : TimeSpan.Zero;
    }

    /// A window of Bloom's on the screen: shown, minimized too (its work may go on), not a QA window drawn off-screen.
    private static bool BloomWindowShown()
    {
        uint me = (uint)Environment.ProcessId;
        bool shown = false;
        Win32.EnumWindows((h, _) =>
        {
            if (!Win32.IsWindowVisible(h) || Win32.GetWindowThreadProcessId(h, out uint pid) == 0 || pid != me) return true;
            if (!Win32.GetWindowRect(h, out var r)) return true;
            if (r.Right - r.Left <= 1 || r.Bottom - r.Top <= 1 || r.Left <= -30000) return true;
            // Windows can host its input indicator in this process even after the last window closes.
            // Other non-activating windows (captures and notices included) must still hold off a GC.
            if ((Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_NOACTIVATE) != 0)
            {
                var name = new StringBuilder(64);
                if (Win32.GetClassName(h, name, name.Capacity) > 0 && name.ToString() is "UAC Input Indicator" or "UAC_InputIndicatorOverlayWnd") return true;
            }
            shown = true;
            return false;
        }, IntPtr.Zero);
        return shown;
    }

    /// The share of all cores in use over half a second.
    private static double CpuBusy()
    {
        if (!Win32.GetSystemTimes(out long idle0, out long kernel0, out long user0)) return 0;
        Thread.Sleep(CpuSample);
        if (!Win32.GetSystemTimes(out long idle1, out long kernel1, out long user1)) return 0;
        long total = kernel1 - kernel0 + (user1 - user0); // kernel time holds the idle time
        return total <= 0 ? 0 : 1 - (double)(idle1 - idle0) / total;
    }
}
