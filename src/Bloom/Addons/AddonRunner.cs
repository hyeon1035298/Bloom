using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Bloom.Core;

namespace Bloom.Addons;

/// One add-on's host process: started with the protocol's arguments, watched for its exit code, started again after an
/// unexpected end (twice, 5 s then 30 s later) but never after a code that says why it stopped (10-15), except 14, and
/// stopped through its named Stop event. A Bloom that quits only lets go of it: the host watches Bloom's process and
/// unloads by itself a little after Bloom is gone, unless a new Bloom (a restart, an update) takes it over in that time.
/// The new Bloom's start then hands its command line to that host and ends with 0, and that host is watched in its place.
internal sealed class AddonRunner : IDisposable
{
    public static readonly TimeSpan[] Retries = { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30) };

    /// After 14 (the symbol files could not be downloaded) the host starts again this often, for as long as it is on:
    /// right after a Windows update Microsoft's symbol server can lack the new build's files for days (issue #21: the
    /// November 2026 update's), and the add-on should come on by itself once they are there. A try that finds them
    /// still missing costs one request per file.
    public static readonly TimeSpan DownloadRetry = TimeSpan.FromMinutes(30);

    /// The host waits up to 10 s for explorer to unload the add-on, so it gets a little more before it is ended by force.
    public static readonly TimeSpan StopWait = TimeSpan.FromSeconds(12);

    private readonly string exe, stopEvent;
    private readonly IReadOnlyList<string> lead;
    private readonly TimeSpan[] retries;
    private readonly TimeSpan stopWait, downloadRetry;
    private readonly Func<int?>? otherHost;
    private readonly Func<ProcessStartInfo, Process?>? launch;
    private readonly bool widget;
    private readonly object gate = new();
    private Process? process;
    private IAddonLaunch? plan;
    private Timer? retry;
    private int failures;
    private bool stopping, disposed;
    // Keep the named event alive even if a very late child hasn't opened it by the timeout.
    // A pending replacement, unlike an explicit Stop, can be resumed by the next choice.
    private EventWaitHandle? switchStop;

    /// `otherHost`: the process id of a host this runner did not start (one a quitting Bloom left running, which this
    /// Bloom's start handed over to), for Stop to wait on and to be watched once a start has handed over to it (HandedTo).
    /// `lead`: arguments before the protocol's (a test's stand-in). `widget`: every start asks for the add-on's own
    /// program (AddonProtocol.RunsWidget), a try again too.
    public AddonRunner(string exe, string stopEvent, Func<int?>? otherHost = null, TimeSpan[]? retries = null, TimeSpan? stopWait = null, IReadOnlyList<string>? lead = null,
        TimeSpan? downloadRetry = null, Func<ProcessStartInfo, Process?>? launch = null, bool widget = false)
    {
        this.exe = exe;
        this.stopEvent = stopEvent;
        this.otherHost = otherHost;
        this.launch = launch;
        this.widget = widget;
        this.retries = retries ?? Retries;
        this.stopWait = stopWait ?? StopWait;
        this.downloadRetry = downloadRetry ?? DownloadRetry;
        this.lead = lead ?? Array.Empty<string>();
    }

    /// The host it starts.
    public string Exe => exe;

    /// It starts the host for the add-on's own program.
    public bool Widget => widget;

    /// Something below changed (any thread).
    public event Action? Changed;

    /// The last exit code seen, null while none.
    public int? LastExit { get; private set; }

    /// It ended unexpectedly more often than it is started again, or could not be started at all.
    public bool GaveUp { get; private set; }

    /// How many processes this runner started (the tests count them).
    public int Spawns { get; private set; }

    /// When Start last began a run (UTC): a state file the host wrote before it belongs to an earlier run.
    public DateTime StartedUtc { get; private set; }

    public bool Running
    {
        get
        {
            lock (gate) return process is not null;
        }
    }

    internal IAddonLaunch? ActiveLaunch
    {
        get { lock (gate) return stopping || disposed ? null : plan; }
    }

    internal bool ReplacementPending
    {
        get { lock (gate) return switchStop is not null; }
    }

    internal bool StopSignalled()
    {
        if (!EventWaitHandle.TryOpenExisting(stopEvent, out var ev)) return false;
        using (ev) return ev.WaitOne(0);
    }

    /// A start again is waiting for its delay.
    public bool Waiting
    {
        get
        {
            lock (gate) return retry is not null;
        }
    }

    /// The host's arguments after `--serve`: this Bloom's process id, its exe (for the host to open it) and its local
    /// data folder (the add-on's data folder is under it, also for a dev copy's own). `standIn`: the host may put up its
    /// own taskbar where it cannot go into explorer. `widget`: it runs the add-on's own program and never goes there.
    public static List<string> Arguments(int bloomPid, string bloomExe, string bloomLocal, bool resetSafeMode, bool standIn = false, bool widget = false)
    {
        var a = new List<string> { AddonProtocol.ServeArg, bloomPid.ToString(System.Globalization.CultureInfo.InvariantCulture), AddonProtocol.BloomArg, bloomExe, AddonProtocol.BloomLocalArg, bloomLocal };
        if (resetSafeMode) a.Add(AddonProtocol.ResetSafeModeArg);
        if (standIn) a.Add(AddonProtocol.StandInArg);
        if (widget) a.Add(AddonProtocol.WidgetArg);
        return a;
    }

    /// Starts the host unless it runs; the count of tries starts over (the user asked, or Bloom started). False when it
    /// could not be started.
    public bool Start(bool resetSafeMode = false, IAddonLaunch? plan = null)
    {
        lock (gate)
        {
            if (disposed) return false;
            if (process is not null) return switchStop is null;
            // A live previous owner can still be consuming its Stop. A start may clear
            // a stale signal only after that owner has finished, never during hand-over.
            using var ev = new EventWaitHandle(false, EventResetMode.ManualReset, stopEvent);
            bool signalled = ev.WaitOne(0);
            if (plan is { StandIn: true } && (switchStop is not null || signalled) && otherHost?.Invoke() is not null)
            {
                // An owner began stopping between the hand-over check and this start.
                // Leave the switch retryable even though nothing was launched.
                this.plan = plan;
                BeginStop();
                SignalSwitchStop();
                return false;
            }
            ClearSwitchStop();
            if (signalled) ev.Reset();
            this.plan = plan;
            retry?.Dispose();
            retry = null;
            stopping = false;
            failures = 0;
            GaveUp = false;
            LastExit = null;
            StartedUtc = DateTime.UtcNow;
            return Spawn(resetSafeMode);
        }
    }

    private bool Spawn(bool resetSafeMode, bool retry = false)
    {
        try
        {
            string folder = Path.GetDirectoryName(exe)!;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
            foreach (string a in lead) psi.ArgumentList.Add(a);
            // Nothing stands in for a widget, and its host refuses both together.
            bool standIn = !widget && (plan is { StandIn: true } || File.Exists(Path.Combine(folder, AddonProtocol.StandInExe)));
            foreach (string a in Arguments(Environment.ProcessId, Environment.ProcessPath ?? "", Paths.Local, resetSafeMode, standIn, widget)) psi.ArgumentList.Add(a);
            plan?.Starting(exe, retry);
            // under the shell, so Task Manager shows the host as a program of its own and not inside Bloom's memory and CPU
            var p = (launch is null ? ShellChild.Start(exe, psi.ArgumentList, psi.WorkingDirectory) ?? Ai.ChildProcess.Spawn(psi) : launch(psi))
                ?? throw new InvalidOperationException("not started");
            Spawns++;
            process = p;
            plan?.Launched(p);
            // the handler first: a host that already ended raises Exited as soon as events are on, and a handler added
            // after that would never hear it
            p.Exited += (_, _) => Ended(p);
            p.EnableRaisingEvents = true;
            Log.Write($"add-on host started: {Path.GetFileName(exe)} pid {p.Id}");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            plan?.Ended();
            Log.Error("add-on host", e);
            GaveUp = true;
            Raise();
            return false;
        }
        Raise();
        return true;
    }

    private void Ended(Process p)
    {
        int code;
        try
        {
            code = p.ExitCode;
        }
        catch (InvalidOperationException)
        {
            code = AddonProtocol.ExitError;
        }
        lock (gate)
        {
            if (process != p) return;
            // A start that ended with 0 may have handed its command line to a host already running. That host serves this
            // Bloom now: its end is met with these same rules, and the launch stays bound, to it.
            var other = !stopping && !disposed && code == AddonProtocol.ExitOk ? HandedTo() : null;
            if (other is null) plan?.Ended();
            else plan?.Launched(other);
            process = other;
            p.Dispose();
            LastExit = code;
            Log.Write($"add-on host ended: {code}");
            if (other is not null) Log.Write($"add-on host handed over to pid {other.Id}: watching it");
            // 0 is a normal end: asked to stop, or handed over. 10-15 say why it stopped and would only end the same way
            // again: the user decides (다시 켜기, 다시 시도). Only 14 can mend by itself (Microsoft publishes the symbol
            // files later), so it is tried again, slowly (DownloadRetry).
            if (!stopping && !disposed && code != AddonProtocol.ExitOk)
            {
                if (code == AddonProtocol.ExitDownload) retry = new Timer(_ => Again(), null, downloadRetry, Timeout.InfiniteTimeSpan);
                else if (!AddonProtocol.IsFinal(code))
                {
                    if (failures < retries.Length) retry = new Timer(_ => Again(), null, retries[failures++], Timeout.InfiniteTimeSpan);
                    else GaveUp = true;
                }
            }
        }
        Raise();
    }

    /// The host otherHost names, which a start that ended with 0 handed its command line to: watched from here on as if
    /// this runner had started it (Ended, Stop, Dispose). Null when there is none, or it can't be opened.
    private Process? HandedTo()
    {
        if (otherHost?.Invoke() is not { } pid) return null;
        Process? p = null;
        try
        {
            p = Process.GetProcessById(pid);
            _ = p.SafeHandle; // held from here on: its id can't go to another program
            // asked again with the handle held: a live process otherHost no longer names took the id before it was held. One
            // that has ended since is still the host, taken all the same: its end is raised as soon as events are on.
            if (otherHost() != pid && !p.HasExited) return null;
            var taken = p;
            taken.Exited += (_, _) => Ended(taken);
            taken.EnableRaisingEvents = true;
            p = null;
            return taken;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null; // gone already, or not this Bloom's to open
        }
        finally
        {
            p?.Dispose();
        }
    }

    private void Again()
    {
        lock (gate)
        {
            retry?.Dispose();
            retry = null;
            if (stopping || disposed || process is not null) return;
            Spawn(false, retry: true);
        }
    }

    /// Asks the host to unload the add-on and end (its Stop event), waits for it, and ends it only when it doesn't. Blocks
    /// for up to StopWait: never on the UI thread.
    public void Stop()
    {
        Process? mine;
        lock (gate)
        {
            BeginStop();
            ClearSwitchStop();
            mine = process;
        }
        StopHost(stopEvent, mine, otherHost, stopWait);
        Raise();
    }

    private void BeginStop()
    {
        stopping = true;
        retry?.Dispose();
        retry = null;
    }

    private void ClearSwitchStop()
    {
        switchStop?.Dispose();
        switchStop = null;
    }

    private void SignalSwitchStop()
    {
        switchStop ??= new EventWaitHandle(false, EventResetMode.ManualReset, stopEvent);
        if (!switchStop.WaitOne(0)) switchStop.Set();
    }

    /// Called under the add-on's lifecycle lock. Decide under the runner lock as well so that an exit
    /// cannot schedule a retry between checking the crash guard and requesting the stop.
    internal bool Replace(Func<IAddonLaunch?, bool, IAddonLaunch?> choose, Func<bool> stillWanted)
    {
        IAddonLaunch? next;
        lock (gate)
        {
            if (disposed || LastExit == AddonProtocol.ExitCrashes) return true;
            // A new choice may retry after a final failure but never revive an explicit stop.
            if (switchStop is null && (stopping ||
                process is null && !GaveUp && !(LastExit is int code && AddonProtocol.IsFinal(code)))) return true;
            next = choose(plan, switchStop is not null);
            if (next is null) return true;
            BeginStop();
        }
        if (!WaitForReplacementStop()) return false;
        return !stillWanted() || LastExit == AddonProtocol.ExitCrashes || Start(plan: next);
    }

    internal bool StopForReplacement()
    {
        lock (gate)
        {
            if (disposed) return false;
            BeginStop();
        }
        return WaitForReplacementStop();
    }

    /// A forwarding process may exit before the host it handed over to. Keep Stop set until both
    /// the exit callback and the live host have gone. Never reset Stop or force a hand-over on timeout.
    private bool WaitForReplacementStop()
    {
        const int PollMs = 25;
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            lock (gate)
            {
                if (disposed) return false;
                if (process is null && otherHost?.Invoke() is null)
                {
                    ClearSwitchStop();
                    return true;
                }
                // A host predating the mode selector can mistake an early Stop for
                // one left by a previous session and clear it when taking its mutex.
                SignalSwitchStop();
            }
            if (elapsed.Elapsed >= stopWait)
            {
                Log.Write($"add-on {Path.GetFileName(exe)}: host still stopping; skipped replacement");
                return false;
            }
            Thread.Sleep(PollMs);
        }
    }

    /// Sets the Stop event and waits for the host: `mine` when this Bloom started it, else the one `otherHost` names.
    public static void StopHost(string stopEvent, Process? mine, Func<int?>? otherHost, TimeSpan wait)
    {
        using var ev = new EventWaitHandle(false, EventResetMode.ManualReset, stopEvent);
        ev.Set();
        Process? other = null;
        try
        {
            var p = mine;
            if (p is null && otherHost?.Invoke() is { } pid)
            {
                try
                {
                    p = other = Process.GetProcessById(pid);
                }
                catch (ArgumentException)
                {
                    // already gone
                }
            }
            if (p is null) return;
            try
            {
                if (p.WaitForExit(wait)) return;
                Log.Write("add-on host did not stop in time: ended");
                p.Kill();
                p.WaitForExit(2000);
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                // ended meanwhile, or not ours to end
            }
        }
        finally
        {
            other?.Dispose(); // the event stays set for a host not known here; Start clears it before the next one
        }
    }

    /// Lets go of the host without stopping it (Bloom quits): no more starts, no more exit codes.
    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            ClearSwitchStop();
            retry?.Dispose();
            retry = null;
            plan?.Ended();
            process?.Dispose();
            process = null;
        }
    }

    private void Raise() => Changed?.Invoke();
}
