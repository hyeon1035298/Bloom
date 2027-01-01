using System;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using Bloom.Native;

namespace Bloom.Core;

/// Records the moments the UI thread stops answering. A pool timer posts a no-op at Input priority (where typed keys
/// wait) and times it on the unbiased clock (the PC's sleep doesn't count); a no-op that waited `Noted` or longer goes to
/// the log with how long and with what tells why (Used): the UI thread at work itself, held up by a collection or by pages
/// read back, or left waiting by a PC that was busy. It watches only while a Bloom window shows (Watching): hidden, nobody
/// waits on the UI thread, and the ten wake-ups a second stop. Until 0.14 a long stall also got a dump (the freezes they
/// were for went with the capture window's software drawing), written by the runtime's createdump, whose console window
/// flashed up each time.
internal sealed class StallWatch : IDisposable
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan Noted = TimeSpan.FromMilliseconds(500);

    private readonly Dispatcher ui;
    private readonly Action<string> log;
    private readonly Timer timer;
    private readonly Lock gate = new();
    private bool watching, stopped;
    private long sent = -1; // when the waiting no-op went out (Now); -1: none out
    private long answered = -1; // when it ran
    private Used? last; // as of the latest no-op that ran, or the start of the watch (the UI thread)
    private string why = ""; // what a stall used, from the no-op before it on (written before `answered`, read after it)

    /// What the UI thread, Bloom and the PC have used so far; the stall lies between two of these.
    private readonly record struct Used(long Cpu, double Gc, uint Faults, long Idle, long All)
    {
        /// Now, asked on the UI thread.
        public static Used Now()
        {
            _ = Win32.GetSystemTimes(out long idle, out long kernel, out long user);
            return new(Win32.ThreadCpu(), GC.GetTotalPauseDuration().TotalMilliseconds, Win32.PageFaults(), idle, kernel + user); // kernel time holds the idle time
        }

        /// " · cpu 40 ms · gc 3 ms · faults 210 · pc 98%": the UI thread's own work, the runtime's pauses, the pages Bloom
        /// got back and the share of all processors in use, since `before`.
        public string Since(Used before)
        {
            long all = All - before.All;
            double busy = all <= 0 ? 0 : 1 - (double)(Idle - before.Idle) / all;
            return $" · cpu {Cpu - before.Cpu} ms · gc {Gc - before.Gc:0} ms · faults {Faults - before.Faults} · pc {busy * 100:0}%";
        }
    }

    public StallWatch(Dispatcher ui, Action<string> log, bool watching = true)
    {
        this.ui = ui;
        this.log = log;
        timer = new Timer(_ => Look());
        Watching(watching);
    }

    /// On while any Bloom window shows. Each switch forgets the no-op out, so the time hidden never counts as a stall.
    public void Watching(bool on)
    {
        lock (gate)
        {
            if (stopped || on == watching) return;
            watching = on;
            Interlocked.Exchange(ref sent, -1);
            Interlocked.Exchange(ref answered, -1);
            last = on && ui.CheckAccess() ? Used.Now() : null;
            timer.Change(on ? Every : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    /// The dumps older versions kept (Local\stalls): the folder goes, with what is in it.
    public static void RemoveOldDumps(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("old stall dumps: " + e.Message);
        }
    }

    /// Milliseconds on the unbiased interrupt clock: it stands still while the PC sleeps or hibernates.
    private static long Now()
    {
        _ = Win32.QueryUnbiasedInterruptTime(out ulong t);
        return (long)(t / 10_000);
    }

    /// One look, then the next one armed (one at a time: a late pool never runs two).
    private void Look()
    {
        if (ui.HasShutdownStarted) return; // quitting: its saving may hold the UI thread on purpose
        long s = Interlocked.Read(ref sent), a = Interlocked.Read(ref answered);
        if (s >= 0 && a >= 0)
        {
            long waited = a - s;
            if (waited >= Noted.TotalMilliseconds) log($"ui stall {waited} ms{why}");
            s = -1;
        }
        if (s < 0)
        {
            Interlocked.Exchange(ref answered, -1);
            Interlocked.Exchange(ref sent, Now());
            ui.BeginInvoke(DispatcherPriority.Input, Answer);
        }
        lock (gate)
            if (watching && !stopped) timer.Change(Every, Timeout.InfiniteTimeSpan);
    }

    private void Answer()
    {
        long at = Now();
        var used = Used.Now();
        why = last is { } before && at - Interlocked.Read(ref sent) >= Noted.TotalMilliseconds ? used.Since(before) : "";
        last = used;
        Interlocked.Exchange(ref answered, at);
    }

    public void Dispose()
    {
        lock (gate)
        {
            stopped = true;
            timer.Dispose();
        }
    }
}
