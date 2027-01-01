using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Addons;

/// What the settings page shows for an add-on.
internal enum AddonState
{
    Dev, // a dev or QA copy: hosts are never started from one (they would reach the user's real taskbar)
    NotShipped, // not downloaded yet, and not in the install folder
    Broken, // its addon.json is wrong, or it needs a newer Bloom
    Off,
    Skipped, // Shift was held while Bloom started
    Starting,
    Running,
    SafeMode, // 10: explorer kept crashing
    NoSymbols, // 11
    Windhawk, // 12
    Blocked, // 13
    Download, // 14
    Restart, // 15: explorer must restart before the add-on can load again
    PdbMissing, // 14 with reason pdbMissing: Microsoft hasn't published the PDB, and porting couldn't cover it
    PortCrashed, // 14 with reason portCrashed: explorer crashed while it ran on ported symbols, which are now set aside
    Standalone, // 16, a service add-on: the same program, installed separately, already runs and holds the devices
    Stopped, // ended some other way, or could not be started
    Checking, // the settings page is waiting for the host's files
}

/// The state, while the symbol files download how far along (0-100; -1 when unknown), and a running add-on's note.
/// Running stays Running with a note, so what waits for a running add-on (the taskbar chat, folders) still works.
/// PortingHost, with Download only: the host tells a 404 apart, so Download is not Microsoft's missing symbol files.
/// HostMessage, with Standalone or Stopped of a service add-on only: the host's own line about why it refused or failed.
internal readonly record struct AddonStatus(AddonState State, int Percent = -1, RunningNote Note = RunningNote.None, bool PortingHost = false,
    string? HostMessage = null);

/// host-state.json and runtime-state.json as far as Bloom reads them (protocol §1).
internal sealed class HostState
{
    public int Pid { get; set; }
    public string? Version { get; set; }
    public string? Phase { get; set; }
    public string? Reason { get; set; }

    /// A service host: where it listens (http://127.0.0.1:<port>), and a line about why it refused or failed.
    public string? Address { get; set; }
    public string? Message { get; set; }
    public HostProgress? Progress { get; set; }
    public bool SafeMode { get; set; }
    public HostLoaded? Loaded { get; set; }

    /// "pdb" or "ported" (protocol §1, optional: an older host writes neither).
    public string? SymbolsSource { get; set; }

    internal sealed class HostProgress
    {
        public long Done { get; set; }
        public long Total { get; set; }
    }

    internal sealed class HostLoaded
    {
        public int Pid { get; set; }
    }
}

internal sealed class RuntimeState
{
    public int Pid { get; set; }
    public string? State { get; set; }
    public string? Reason { get; set; }
}

/// One add-on, shipped or the user's own: its manifest, its run copy and host, and its status for the settings page.
internal sealed class Addon
{
    private readonly AddonStore store;
    private readonly object gate = new();
    private volatile AddonRunner? runner;
    private FileSystemWatcher? watcher;
    private volatile bool problem;
    private volatile bool detached;

    /// The last Start failed (its run copy couldn't be made); Start logged why.
    public bool StartFailed => problem;

    public Addon(string id, AddonStore store, bool user = false)
    {
        Id = id;
        User = user;
        this.store = store;
        Catalog = user ? null : AddonCatalog.Find(id);
        Load();
    }

    /// The Bloom this is, as an add-on's minBloom is compared with it.
    internal static Version Bloom
    {
        get
        {
            var v = typeof(Addon).Assembly.GetName().Version ?? new Version(0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// The manifest from the source folder (again after a download), and whether this Bloom can use it.
    private void Load()
    {
        AddonManifest? m = null;
        bool broken = false;
        try
        {
            m = store.Shipped(Id);
            if (m is not null && !m.Fits(Bloom))
            {
                Log.Write($"add-on {Id}: needs Bloom {m.MinBloom}");
                broken = true;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Error("add-on " + Id, e);
            broken = true;
        }
        if (IsTaskbar) FlushValues();
        Broken = broken;
        Manifest = m;
        schemaRead = false;
        values = null;
    }

    public string Id { get; }

    /// One the user put in the user-addons folder (AddonStore.User), not one of Bloom's.
    public bool User { get; }

    private bool IsTaskbar => !User && Id == AddonProtocol.Id;

    internal TaskbarRun? DirectTaskbar => IsTaskbar && !detached && On && QaStatus is null ? (runner?.ActiveLaunch as TaskbarLaunch)?.Direct : null;

    /// The add-on's manifest, shipped or downloaded; null while it is neither (or it couldn't be read).
    public AddonManifest? Manifest { get; private set; }

    public bool Broken { get; private set; }

    /// The download on the page: how far it is, or why the last one failed.
    public AddonFetch Fetch { get; } = new();

    /// The version the host was last started from this run.
    public string? StartedVersion { get; private set; }

    /// Its line in Bloom's catalog (where its releases come from); null for the user's own add-ons. The tests set one.
    public AddonCatalog.Entry? Catalog { get; internal set; }

    /// Its latest release as last read from its repository; null while none was read. The tests set one.
    public AddonRelease? Latest { get; internal set; }

    private long lookedAt = long.MinValue;

    /// The last read of its latest release began within `age` (on the clock Environment.TickCount64 keeps), and a new one
    /// is marked as begun now when it didn't: the settings page reads it once in that time, however often it is drawn.
    internal bool LookedWithin(TimeSpan age)
    {
        long now = Environment.TickCount64, was = Interlocked.Read(ref lookedAt);
        if (was != long.MinValue && now - was < (long)age.TotalMilliseconds) return true;
        return Interlocked.CompareExchange(ref lookedAt, now, was) != was;
    }

    /// The release to download: the latest one when it is later than the version here (a downloaded or bundled one; any
    /// when it has none or a broken one), not before the catalog's minVersion and not needing a newer Bloom. Null
    /// otherwise, and for the user's own add-ons.
    public AddonRelease? Offer() => User || store.DownloadRoot is null || Catalog is not { } c ? null : Pick(Latest, c, Broken ? null : Manifest?.Version, Bloom);

    /// Offer's rule: a release is never one before what is here (a downgrade) or before the catalog's floor.
    internal static AddonRelease? Pick(AddonRelease? latest, AddonCatalog.Entry catalog, string? have, Version bloom) =>
        latest is { } r && r.Id == catalog.Id && r.Fits(bloom) && AddonCatalog.Compare(r.Version, catalog.MinVersion) >= 0
            && (have is null || AddonCatalog.Newer(r.Version, have)) ? r : null;

    /// Reads its latest release and, when that is one to download (Offer), downloads it, checks it and puts it in as this
    /// add-on's source: Fetch shows it busy at once, the rest runs on a worker thread. A new version is put to work at once
    /// while the add-on is on: its host, when one runs, is stopped and started again from it. `resetSafeMode`: that start
    /// also clears the record of Explorer's crashes (the switch just turned on, AddonHub.Bring).
    public Task Update(HttpClient http, bool resetSafeMode = false)
    {
        if (Catalog is not { } c || store.DownloadRoot is not { } root || !Fetch.Begin()) return Task.CompletedTask;
        AddonHub.Notify();
        return Task.Run(() => Updated(http, c, root, resetSafeMode));
    }

    private async Task Updated(HttpClient http, AddonCatalog.Entry c, string root, bool resetSafeMode)
    {
        AddonFailure? failed = null;
        try
        {
            LookedWithin(TimeSpan.Zero);
            Latest = await AddonLatest.Fetch(http, c).ConfigureAwait(false);
            if (Offer() is { } e) await Fetched(http, e, root, resetSafeMode).ConfigureAwait(false);
        }
        catch (AddonDownloadException x)
        {
            Log.Write($"add-on {Id}: update failed ({x.Reason}): {x.Message}");
            failed = x.Reason;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log.Error("add-on " + Id, x);
            failed = AddonFailure.Disk;
        }
        catch (Exception x) when (x is InvalidOperationException or OperationCanceledException or HttpRequestException)
        {
            Log.Error("add-on " + Id, x);
            failed = AddonFailure.Network;
        }
        finally
        {
            Fetch.End(failed);
            AddonHub.Notify();
        }
    }

    /// Reads its latest release only (the settings page, for the 업데이트 it may offer); true once read. A failure is
    /// logged and leaves the last one read.
    public async Task<bool> Look(HttpClient http)
    {
        if (Catalog is not { } c) return false;
        bool read = false;
        try
        {
            Latest = await AddonLatest.Fetch(http, c).ConfigureAwait(false);
            read = true;
        }
        catch (AddonDownloadException x)
        {
            Log.Write($"add-on {Id}: latest release not read ({x.Reason}): {x.Message}");
        }
        catch (Exception x) when (x is InvalidOperationException or OperationCanceledException or HttpRequestException)
        {
            Log.Error("add-on " + Id, x);
        }
        AddonHub.Notify();
        return read;
    }

    private async Task Fetched(HttpClient http, AddonRelease e, string root, bool resetSafeMode)
    {
        await AddonDownload.Install(http, e, root, commit =>
        {
            lock (gate)
            {
                commit();
                Load();
            }
        }, (done, total) =>
        {
            if (Fetch.Report(done, total)) AddonHub.Notify();
        }, CancellationToken.None).ConfigureAwait(false);
        Log.Write($"add-on {Id}: {e.Version} downloaded");
        if (!On || AddonHub.SkippedByShift) return;
        // at once: the host of the version before is stopped (explorer lets go of its DLLs) and this one starts
        if (StartedVersion is { } was && was != e.Version)
        {
            Log.Write($"add-on {Id}: from {was} to {e.Version} now");
            Stop();
        }
        Start(resetSafeMode);
    }

    public string DataDir => store.DataDir(Id);

    /// The Stop event of this add-on's host.
    public string StopEvent => $@"Local\Bloom.Addon.{Id}.Stop";

    public bool On => Settings.Current.AddonsOn.Contains(Id);

    /// QA pictures: the status to show instead of the real one.
    public AddonStatus? QaStatus { get; set; }

    private AddonSchema? schema;
    private AddonValues? values;
    private TaskbarCommands? commands;
    private bool schemaRead;

    /// The settings schema it comes with (read once per manifest; null without one, or when its hash doesn't match).
    public AddonSchema? Schema
    {
        get
        {
            if (!schemaRead)
            {
                schema = Broken || Manifest is not { } m ? null : AddonSchema.Load(store.SourceDir(Id), m);
                schemaRead = true;
            }
            return schema;
        }
    }

    /// The user's values for the schema's settings (null without a schema).
    public AddonValues? Values
    {
        get
        {
            if (values is { } current) return current;
            if (Schema is not { } s) return null;
            var fresh = new AddonValues(AddonHub.UserValuesFile(Id), Path.Combine(DataDir, AddonProtocol.ValuesFile), s, IsTaskbar ? TaskbarChanged : null);
            if (!IsTaskbar) return values = fresh;
            return Interlocked.CompareExchange(ref values, fresh, null) ?? fresh;
        }
    }

    internal void FlushValues() => values?.Flush();

    /// A save can finish on the UI thread. The worker shares Start/Stop's gate, and rechecks the
    /// last published choice there: changes while stopping need only one replacement host.
    private void TaskbarChanged(AddonValues saved)
    {
        if (!AddonHub.Offered || AddonHub.SkippedByShift || detached) return;
        _ = Task.Run(() =>
        {
            lock (gate)
            {
                bool Wanted() => !detached && AddonHub.Offered && !AddonHub.SkippedByShift && On &&
                    ReferenceEquals(values, saved) && !Broken;
                if (!Wanted() || runner is not { } r) return;
                if (hostState.Read(Path.Combine(DataDir, AddonProtocol.HostStateFile)) is { SafeMode: true } safe &&
                    (r.GaveUp || IsHost(safe.Pid))) return;
                // The very first start may have timed out waiting for the previous Bloom's
                // host, before the runner was bound to these values or this version.
                if (r.ReplacementPending && r.StartedUtc == default)
                {
                    Start();
                    return;
                }
                if (StartedVersion != Manifest?.Version) return;
                try
                {
                    if (!TaskbarLaunch.Switch(r, saved, () =>
                    {
                        ForgetHost();
                        if (!Wanted() || StartedVersion != Manifest?.Version) return false;
                        problem = false;
                        return true;
                    })) problem = true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    Log.Error("taskbar switch", e);
                    problem = true;
                }
            }
            AddonHub.Notify();
        });
    }

    /// Folder commands to the mod in this add-on's data folder.
    public TaskbarCommands Commands => commands ??= new TaskbarCommands(DataDir);

    /// Read only the selected bar's pins. The host and its independent bar have different pids.
    public TaskbarState? State(AddonStatus? status = null) =>
        Commands.ReadState(Values?.TaskbarRoute ?? TaskbarMode.Route.Legacy, status ?? Status(),
            (pid, written) => TaskbarWindows.LiveBar(pid, written, DataDir, Manifest));

    /// Makes the run copy and values.json and starts the host (a worker thread: copying and hashing read the disk).
    public void Start(bool resetSafeMode = false)
    {
        if (!AddonHub.Offered) return;
        lock (gate)
        {
            // switched off while its latest release was read (Bring): Stop takes this lock too, so whichever of the two
            // runs first, the add-on ends off
            if (!On) return;
            if (Broken || Manifest is not { } m) return;
            try
            {
                // A timed-out switch still owns its Stop, even if the process has
                // since exited. Finish it before replacing the runner or its files.
                if (IsTaskbar && runner is { ReplacementPending: true } pending)
                {
                    if (!pending.StopForReplacement()) throw new IOException("Taskbar host still stopping");
                    ForgetHost();
                    if (!On || detached) return;
                }
                string dir = store.RunCopy(m, runner is { Running: true } ? null : StepDown);
                // the host the last Bloom left running from another folder (a build beside a held copy) runs another
                // build: handed this Bloom's process it would keep running it
                if (runner is not { Running: true } && OtherHostDir() is { } other &&
                    !string.Equals(Path.GetFullPath(other), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                    StepDown();
                store.Prune(m, dir);
                // from the setting, not the UI's theme: at a start from sign-in this runs before the UI has made it
                AddonHub.FollowTheme(this, SystemTheme.Dark(Settings.Current.Theme));
                var taskbar = IsTaskbar && Values is { TaskbarRoute: not TaskbarMode.Route.Legacy } v ? v : null;
                var prepared = taskbar?.PrepareTaskbar();
                if (taskbar is null) AddonHub.WriteValues(this);
                Watch();
                // a version downloaded since the last start, or a build beside a held copy (RunCopy), runs from its own
                // folder: a runner of another one that has stopped is let go
                string exe = Path.Combine(dir, m.HostExe);
                bool widget = AddonProtocol.RunsWidget(m);
                if (runner is { Running: false } old && (StartedVersion != m.Version || old.Widget != widget || !string.Equals(old.Exe, exe, StringComparison.OrdinalIgnoreCase)))
                {
                    old.Changed -= AddonHub.Notify;
                    old.Dispose();
                    runner = null;
                }
                if (runner is null)
                {
                    var r = new AddonRunner(exe, StopEvent, OtherHost, widget: widget);
                    r.Changed += AddonHub.Notify;
                    runner = r;
                }
                // A restart can arrive after a save but before its switch worker ran. A same-build
                // host still serving the previous selection must not take this start over.
                if (prepared is { } route && !runner.Running && OtherHost() is int pid &&
                    (hostState.Read(Path.Combine(DataDir, AddonProtocol.HostStateFile)) is not { } h ||
                        h.Pid != pid || !TaskbarMode.Matches(route, h) || runner.StopSignalled()))
                {
                    if (!runner.StopForReplacement()) throw new IOException("Taskbar host still stopping");
                    ForgetHost();
                }
                if (taskbar is not null && (!On || detached)) return;
                problem = false;
                bool wasRunning = runner.Running; // then Start leaves it, and its version, as they are
                var plan = IsTaskbar ? new TaskbarLaunch(taskbar, prepared, () => Manifest) : null;
                if (!runner.Start(resetSafeMode, plan) && taskbar is not null) problem = true;
                if (!wasRunning) StartedVersion = m.Version;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Log.Error("add-on " + Id, e);
                problem = true;
            }
        }
        AddonHub.Notify();
    }

    /// The run copy of this version is another build of it (a local install over the downloaded release, or the other way
    /// round) and the host the last Bloom left running runs from it, with explorer holding its DLLs, or that host runs
    /// from another folder (a build beside a held copy, AddonStore.RunCopy). A start would only
    /// hand that host this Bloom's process and keep the other build; the copy can't be replaced while it runs, and without
    /// a start the host ends once its wait for a new Bloom is over. So it is stopped first, the way a host of another
    /// version steps down for a new one, and this build starts in its place.
    private void StepDown()
    {
        Log.Write($"add-on {Id}: the host the last Bloom left running is another build of {Manifest?.Version}; stopping it");
        AddonRunner.StopHost(StopEvent, null, OtherHost, AddonRunner.StopWait);
    }

    /// The folder of the host the last Bloom left running; null when there is none or it can't be read.
    private string? OtherHostDir()
    {
        if (OtherHost() is not { } pid) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            return Path.GetDirectoryName(p.MainModule?.FileName);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// The switch's worker may run after a later switch back on. Check under Start's lock so the
    /// later start either follows this stop or makes it unnecessary. False for a superseded stop.
    internal bool StopIfOff()
    {
        lock (gate)
        {
            if (On) return false;
            Stop();
            return true;
        }
    }

    /// Stops the host and waits for it (up to AddonRunner.StopWait: a worker thread). Also one this Bloom didn't start.
    public void Stop()
    {
        if (!AddonHub.Offered || Manifest is null) return;
        lock (gate)
        {
            if (runner is { } r) r.Stop();
            else AddonRunner.StopHost(StopEvent, null, OtherHost, AddonRunner.StopWait);
        }
        ForgetHost();
        AddonHub.Notify();
    }

    /// Bloom quits: the host is let go, not stopped. It watches Bloom's process and unloads a little after Bloom is gone,
    /// unless the next Bloom (a restart for an update or a language) takes it over first — the taskbar doesn't flash.
    public void Detach()
    {
        detached = true;
        runner?.Dispose();
        watcher?.Dispose();
        watcher = null;
        ForgetHost();
    }

    /// The host stopped or let go: the handle IsHost kept goes with it, so the ended process's id is not held.
    private void ForgetHost()
    {
        lock (hostGate)
        {
            knownHost?.Dispose();
            knownHost = null;
        }
    }

    public AddonStatus Status() => ReadStatus(AddonHub.Offered, On, Manifest);

    /// Settings takes the switch and manifest on its own thread before asking the host on a worker.
    internal AddonStatus ReadStatus(bool offered, bool on, AddonManifest? manifest)
    {
        if (QaStatus is { } qa) return qa;
        var r = runner;
        HostState? host = null;
        RuntimeState? runtime = null;
        bool alive = false;
        if (offered && manifest is not null && !Broken && on)
        {
            host = hostState.Read(Path.Combine(DataDir, AddonProtocol.HostStateFile));
            // a service host writes no runtime-state.json
            if (!manifest.IsService) runtime = runtimeState.Read(Path.Combine(DataDir, AddonProtocol.RuntimeStateFile));
            alive = r?.Running == true || (host is { Pid: > 0 } && IsHost(host.Pid));
            // no runtime's file has to agree with these: one that a host left behind would speak for the next host
            if (host is { Phase: AddonProtocol.PhaseRunning } active && (IsTaskbar || active.Reason == AddonProtocol.ReasonWidget) && !IsHost(active.Pid)) host = null;
            // a service host's file counts while the process it names is the host, or when that host ended on its own
            // since this run started and the file says why: a file left by an earlier run says nothing
            if (manifest.IsService && host is { } h && !IsHost(h.Pid) && !(r is not null && EndedSince(h, r.StartedUtc))) host = null;
        }
        return AddonHub.Decide(new AddonHub.Facts(offered, manifest is not null, Broken, on, AddonHub.SkippedByShift, r is not null,
            alive, r?.Waiting == true, r?.LastExit, r?.GaveUp == true || problem, host, runtime,
            manifest?.Files.ContainsKey(AddonProtocol.PortSources) == true, manifest?.IsService == true, IsTaskbar));
    }

    /// A service add-on's host-state.json while its host runs: phase, address, reason and message; null for any other
    /// add-on, or when no live host wrote it. It reads this copy's own data folder and does not need the add-on to be on
    /// or Offered, so a dev or QA copy can connect to a host started by hand with --bloom-local. Without a manifest (a
    /// copy that has not downloaded the add-on) any live process with the written id counts.
    public (string Phase, string? Address, string? Reason, string? Message)? ServiceState()
    {
        if (!(Manifest?.IsService ?? Catalog?.Service ?? false)) return null;
        if (hostState.Read(Path.Combine(DataDir, AddonProtocol.HostStateFile)) is not { Pid: > 0 } h) return null;
        if (!(Manifest is not null ? IsHost(h.Pid) : IsLive(h.Pid))) return null;
        return (h.Phase ?? AddonProtocol.PhaseStarting, h.Address, h.Reason, h.Message);
    }

    /// A service host's last word: it refused, or stopped on an error, and wrote so after `since` (the runner's start).
    /// A plain stop (the user turned it off, Bloom let it go) gives no reason and is not one.
    private bool EndedSince(HostState h, DateTime since) =>
        (h.Phase == AddonProtocol.PhaseRefused || (h.Phase == AddonProtocol.PhaseStopped && h.Reason == AddonProtocol.ReasonError))
        && File.GetLastWriteTimeUtc(Path.Combine(DataDir, AddonProtocol.HostStateFile)) >= since;

    private static bool IsLive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// The process id in host-state.json while that process is this add-on's host.
    private int? OtherHost() =>
        hostState.Read(Path.Combine(DataDir, AddonProtocol.HostStateFile)) is { Pid: > 0 } h && IsHost(h.Pid) ? h.Pid : null;

    private readonly AddonStateCache<HostState> hostState = new();
    private readonly AddonStateCache<RuntimeState> runtimeState = new();
    private readonly object hostGate = new();
    private Process? knownHost; // the last process found to be the host, its handle held (hostGate)
    private string? knownHostName;

    /// The process is this add-on's host. Its name is looked up once (that walks the system's process list); the process
    /// found is kept with its handle open, which keeps its id from going to another process, and later calls only ask
    /// whether it has exited.
    private bool IsHost(int pid)
    {
        if (Manifest is not { } manifest) return false;
        string name = Path.GetFileNameWithoutExtension(manifest.HostExe);
        lock (hostGate)
        {
            try
            {
                if (knownHost is { } known && known.Id == pid && knownHostName == name && !known.HasExited) return true;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // asked afresh below
            }
            knownHost?.Dispose();
            knownHost = null;
            Process? p = null;
            try
            {
                p = Process.GetProcessById(pid);
                if (p.HasExited || !string.Equals(p.ProcessName, name, StringComparison.OrdinalIgnoreCase)) return false;
                try
                {
                    _ = p.SafeHandle; // held from here on: HasExited asks this process, never a later one with its id
                    (knownHost, knownHostName, p) = (p, name, null);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // no handle to keep (a host of another rank): it is the host, looked up again next time
                }
                return true;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
            finally
            {
                p?.Dispose();
            }
        }
    }

    /// The state files the host and runtime write: the settings page follows them while it is open. Not values.json:
    /// Bloom writes it itself, over and over while a slider is dragged, and the page redrawn for it would drop the
    /// slider from under the pointer.
    private void Watch()
    {
        if (watcher is not null) return;
        Directory.CreateDirectory(DataDir);
        var w = new FileSystemWatcher(DataDir, "*.json") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, IncludeSubdirectories = IsTaskbar };
        string standalone = Path.Combine(TaskbarState.Standalone, AddonProtocol.StateFile);
        void Seen(FileSystemEventArgs e)
        {
            // Ignore version directories and command traffic (standalone/inbox and outbox).
            if (string.Equals(e.Name, standalone, StringComparison.OrdinalIgnoreCase) ||
                e.ChangeType != WatcherChangeTypes.Deleted && e.Name == Path.GetFileName(e.Name) &&
                !string.Equals(e.Name, AddonProtocol.ValuesFile, StringComparison.OrdinalIgnoreCase)) AddonHub.Notify();
        }
        w.Changed += (_, e) => Seen(e);
        w.Created += (_, e) => Seen(e);
        w.Renamed += (_, e) => Seen(e);
        if (IsTaskbar) w.Deleted += (_, e) => Seen(e);
        // Publish watcher before reading Followed so a concurrent FollowAll cannot skip this add-on.
        watcher = w;
        w.EnableRaisingEvents = AddonHub.Followed;
    }

    /// The settings page (or an install batch) follows the add-ons, or no longer does: the folder is watched only then
    /// (no directory handle and no events while nobody listens).
    internal void Following(bool on)
    {
        if (watcher is not { } w) return;
        try
        {
            w.EnableRaisingEvents = on;
        }
        catch (Exception e) when (e is ObjectDisposedException or IOException or ArgumentException)
        {
            /* let go meanwhile (Detach, an uninstall), or its folder went: Watch makes a new one */
        }
    }
}

/// Bloom's add-ons (the taskbar one and the others its catalog offers, downloaded from Settings > Add-ons or in a local
/// install's folder) and the user's own, their start with Bloom and their status.
internal static class AddonHub
{
    /// Only the user's own Bloom starts hosts: never a dev or QA copy (--data, which every QA mode needs) or another
    /// instance — the same rule as the elevated Win-key helper (ElevatedWinKey.Offered). A host reaches the real explorer.
    public static bool Offered => !Paths.IsDev && Paths.InstanceId == "Bloom";

    /// Shift was held as Bloom started: no add-on starts this run (the way out of an add-on that breaks the taskbar).
    public static bool SkippedByShift { get; private set; }

    private static readonly Lock listening = new();
    private static Action? changed;

    /// A status may have changed (any thread; bursts arrive as one, a moment later). The add-ons' folders are watched
    /// only while something listens (Addon.Following).
    public static event Action? Changed
    {
        add
        {
            lock (listening)
            {
                changed += value;
                FollowAll();
            }
        }
        remove
        {
            lock (listening)
            {
                changed -= value;
                FollowAll();
            }
        }
    }

    /// Something listens to Changed.
    internal static bool Followed => Volatile.Read(ref changed) is not null;

    private static void FollowAll()
    {
        if (Volatile.Read(ref all) is not { } addons) return; // none made yet: each one's Watch reads Followed
        bool on = changed is not null;
        foreach (var a in addons) a.Following(on);
    }

    private static Addon[]? all;

    /// Read once a run: an add-on put in the user's folder later shows after Bloom restarts.
    public static IReadOnlyList<Addon> All => LazyInitializer.EnsureInitialized(ref all, () => Discover(AddonStore.Default, AddonStore.User, AddonCatalog.BuiltIn).ToArray());

    public static Addon Taskbar => All[0];

    /// Keep the add-on in the same theme as the launcher, including system overrides to transparency.
    public static void FollowTheme(bool dark)
    {
        foreach (var a in All) FollowTheme(a.Schema, a.Values, dark, Ui.Theme.GlassAllowed, Ui.UiStyle.Key);
    }

    internal static void FollowTheme(Addon a, bool dark) =>
        FollowTheme(a.Schema, a.Values, dark, Native.SystemEffects.GlassAllowed(), Ui.UiStyle.Key);

    /// The key an add-on reads Bloom's 스타일 from. Not pill.style: the taskbar add-on has that one already (its pills'
    /// background: bloom | glass | windowGlass).
    internal const string StyleKey = "pill.uiStyle";

    /// Each key only while the add-on's schema has it (an older add-on has no pill.glass or pill.uiStyle, and reads
    /// a missing pill.uiStyle as the default style); written once when any changed. `style`: a Ui.UiStyle key.
    internal static void FollowTheme(AddonSchema? schema, AddonValues? v, bool dark, bool glass, string style = Ui.UiStyle.DefaultKey)
    {
        if (schema is null || v is null) return;
        bool changed = false;
        string theme = dark ? "dark" : "light";
        if (schema["pill.theme"] is not null && v.Text("pill.theme") != theme)
        {
            v.Set("pill.theme", theme);
            changed = true;
        }
        if (schema["pill.glass"] is not null && v.Bool("pill.glass") != glass)
        {
            v.Set("pill.glass", glass);
            changed = true;
        }
        // A two-style add-on understands Glass, but would silently fall back to solid for Liquid.
        if (style == Ui.UiStyle.LiquidKey && schema[StyleKey] is { } item &&
            !item.Options.Any(o => o.Value == style) && item.Options.Any(o => o.Value == Ui.UiStyle.GlassKey))
            style = Ui.UiStyle.GlassKey;
        if (schema[StyleKey] is not null && v.Text(StyleKey) != style)
        {
            v.Set(StyleKey, style);
            changed = true;
        }
        if (changed) v.Flush();
    }

    /// Bloom's add-ons besides the taskbar one: the others its catalog offers, in the catalog's order.
    public static IEnumerable<Addon> Listed => All.Skip(1).Where(a => !a.User);

    /// The user's own add-ons, in id order.
    public static IEnumerable<Addon> Users => All.Where(a => a.User);

    /// The shipped taskbar add-on first, then the others the catalog offers (downloaded into Bloom's own store as the
    /// taskbar one is), then each one in the user's folder; a user one with an id already listed is left out (it would
    /// share that one's data folder and switch).
    internal static List<Addon> Discover(AddonStore shipped, AddonStore user, IEnumerable<AddonCatalog.Entry>? catalog = null)
    {
        var list = new List<Addon> { new(AddonProtocol.Id, shipped) };
        foreach (var e in catalog ?? Enumerable.Empty<AddonCatalog.Entry>())
            if (list.All(a => a.Id != e.Id)) list.Add(new Addon(e.Id, shipped) { Catalog = e });
        foreach (string id in user.Ids())
            if (list.All(a => a.Id != id)) list.Add(new Addon(id, user, user: true));
        return list;
    }

    /// How long after Bloom's start, and then how often while it runs, the add-ons switched on look for a new release.
    internal static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(20), Every = TimeSpan.FromHours(24);

    /// Looks at the add-ons' releases by themselves: only while 설정 > 정보 > 켤 때 업데이트 확인 is on (one who turned it
    /// off wants no look at GitHub Bloom didn't ask for), and never in a dev or QA copy.
    private static bool AutoLook => Offered && Settings.Current.UpdateCheck;

    private static Timer? daily;

    /// Bloom starts: the add-ons switched on start on worker threads, each with the version it has, and look for a new
    /// release a little later and then once a day (one found is put to work at once, Addon.Update). `autostart`: started at
    /// sign-in (logged with the time since then, for comparing the ways Bloom is started at sign-in).
    public static void Begin(bool autostart)
    {
        if (!Offered) return;
        daily ??= new Timer(_ => LookAll(), null, FirstLook, Every);
        if (Settings.Current.AddonsOn.Count == 0) return;
        if ((Native.Win32.GetAsyncKeyState(0x10 /* VK_SHIFT */) & 0x8000) != 0)
        {
            SkippedByShift = true;
            Log.Write("add-ons: Shift held at start, none started");
            return;
        }
        // the taskbar one first, here up to its first wait (a download when it has nothing to run yet), then the others
        // side by side, each on a worker thread of its own: a start hashes its run copy and starts its host (0.2-0.4 s at
        // a cold sign-in), so in a row the last would wait a second for the rest. Each start works in its own add-on's
        // folders and under its own lock.
        _ = Task.Run(() =>
        {
            var on = All.Where(a => a.On).ToList();
            var first = on.Contains(Taskbar) ? BeginOne(Taskbar, autostart) : Task.CompletedTask;
            return Task.WhenAll(on.Where(a => a != Taskbar).Select(a => Task.Run(() => BeginOne(a, autostart))).Prepend(first));
        });
    }

    /// One add-on's start with Bloom: what goes wrong in it is logged, and the others start all the same.
    private static async Task BeginOne(Addon a, bool autostart)
    {
        try
        {
            await Bring(a, fresh: false).ConfigureAwait(false);
            if (autostart)
                Log.Write($"add-on {a.Id}: {(a.StartFailed ? "did not start" : "started")} from --autostart, {LogonTask.SinceSignIn()} after sign-in");
        }
        catch (Exception e)
        {
            Log.Error("add-on " + a.Id, e);
        }
    }

    /// The timer's look: every add-on switched on updates (not this run when Shift was held at the start).
    private static void LookAll()
    {
        if (!AutoLook || SkippedByShift) return;
        foreach (var a in All.Where(a => a.On && !a.User)) _ = Update(a);
    }

    /// The switch on the settings page: saved at once, the host started (after its latest release is read, and downloaded
    /// when newer, Bring) or stopped on a worker thread.
    public static Task Set(Addon a, bool on)
    {
        var list = Settings.Current.AddonsOn;
        list.Remove(a.Id);
        if (on) list.Add(a.Id);
        else if (a.Id == RunCardProtocol.PipeKind) RunCardLink.Disabled();
        Settings.Save();
        LogonTask.SyncLater();
        Notify();
        return on ? Task.Run(() => Bring(a, fresh: true)) : Task.Run(a.StopIfOff);
    }

    /// Starts the add-on. Just switched on (`fresh`) or with nothing to run yet, its latest release is read (and
    /// downloaded when newer) first, so it starts once, with the newest; at Bloom's start the version it has starts at
    /// once (the taskbar isn't held up) and the timer's look comes later. A look that fails leaves the version it has,
    /// which starts as before. Switched on, it also clears the record of Explorer's crashes, as 다시 켜기 does: turning it
    /// off and on is how people try to bring it back, and the record would stop it again at once.
    private static async Task Bring(Addon a, bool fresh)
    {
        // a newer release found here starts in Update, before the start below: it clears the record too
        if (fresh || a.Manifest is null || a.Broken) await a.Update(Http, resetSafeMode: fresh).ConfigureAwait(false);
        a.Start(resetSafeMode: fresh);
    }

    /// 다시 켜기 (safe mode cleared) and 다시 시도.
    public static Task Retry(Addon a, bool resetSafeMode) => Task.Run(() => a.Start(resetSafeMode));

    /// The client the add-ons' releases are read and downloaded over: the API chats' shared one.
    private static HttpClient Http => Ai.ApiClient.Shared;

    /// 받기, 업데이트 and 다시 받기, the switch and the timer: its latest release read and, when newer, downloaded and put to
    /// work (Addon.Update), on a worker thread. Also in a dev or QA copy (into its own data folder), where nothing is
    /// started from it.
    public static Task Update(Addon a) => a.Update(Http);

    /// 설정 > 정보 > 업데이트 확인, with Bloom's own look: every add-on switched on looks for its latest release now and
    /// puts a newer one to work (as the daily look does), and the others read theirs so their page can offer 업데이트.
    public static void CheckNow()
    {
        if (!Offered) return;
        foreach (var a in All.Where(a => !a.User && a.Catalog is not null && !a.Fetch.Busy))
            _ = a.On && !SkippedByShift ? Update(a) : Task.Run(() => a.Look(Http));
    }

    /// 설정 > 애드온's 업데이트 확인: each of `addons` reads its latest release now (no download); for each, whether it was
    /// read.
    public static Task<bool[]> LookNow(IEnumerable<Addon> addons) => Task.WhenAll(addons.Select(a => Task.Run(() => a.Look(Http))));

    /// The settings page is drawn: each of `addons` whose latest release wasn't read in the last day reads it (no
    /// download), so the page can offer 업데이트 for one that is off too.
    public static void Look(IEnumerable<Addon> addons)
    {
        foreach (var a in addons)
            if (a.Catalog is not null && !a.Fetch.Busy && !a.LookedWithin(Every)) _ = Task.Run(() => a.Look(Http));
    }

    /// Bloom quits: every host let go, none stopped (Addon.Detach).
    public static void Quit()
    {
        if (all is null) return;
        foreach (var a in all) a.Detach();
    }

    public static void FlushValues()
    {
        if (all is null) return;
        foreach (var a in all) a.FlushValues();
    }

    /// Before the data is deleted (reset, uninstall): every host stopped and waited for, so explorer lets go of the
    /// run copy and the host of its files. Blocks; never on the UI thread.
    public static void StopAll()
    {
        foreach (var a in All) a.Stop();
    }

    /// The user's values for the add-on, kept with Bloom's settings.
    public static string UserValuesFile(string id) => Path.Combine(Paths.Data, "addons", id, "settings.json");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string ValuesText(JsonObject values) => values.ToJsonString(Indented);

    /// values.json for the runtime: the user's values as they are ({} while none were brought in: the runtime then uses
    /// the mod's defaults). Written only when it differs; the runtime reads it again on each change.
    public static void WriteValues(Addon a)
    {
        if (AddonValues.Read(UserValuesFile(a.Id)) is not { } read) return;
        WriteValues(Path.Combine(a.DataDir, AddonProtocol.ValuesFile), read);
    }

    internal static bool WriteValues(string values, JsonObject read)
    {
        string text = ValuesText(read);
        Directory.CreateDirectory(Path.GetDirectoryName(values)!);
        return File.Exists(values) && File.ReadAllText(values) == text || Json.TrySaveText(values, text);
    }

    /// A state file the host or runtime writes; null when it is missing, being replaced or not readable as one.
    public static T? ReadState<T>(string file) where T : class
    {
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(s, Json.Options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static int queued;

    public static void Notify()
    {
        if (!Followed || Interlocked.Exchange(ref queued, 1) == 1) return; // nobody listens: nothing to wait for
        _ = Task.Delay(250).ContinueWith(_ =>
        {
            Volatile.Write(ref queued, 0);
            Volatile.Read(ref changed)?.Invoke();
        }, TaskScheduler.Default);
    }

    /// What the status is decided from: the switch, the runner, and the host's and runtime's state files.
    internal readonly record struct Facts(bool Offered, bool Shipped, bool Broken, bool On, bool Skipped, bool Started,
        bool HostAlive, bool Waiting, int? LastExit, bool Failed, HostState? Host, RuntimeState? Runtime, bool PortingHost = false,
        bool Service = false, bool Taskbar = false);

    /// A service add-on's running state, including the address of its live host:
    /// (phase, address, reason, message) of its live host, null when it is not a service add-on or has no live host.
    public static (string Phase, string? Address, string? Reason, string? Message)? ServiceState(string id) =>
        All.FirstOrDefault(a => a.Id == id)?.ServiceState();

    /// A service add-on has no explorer to wait for: it is Running when its host says so, Starting before that, and
    /// Standalone when the same program already runs apart from Bloom (exit 16 or the host's own refusal). A Standalone or
    /// Stopped carries the line the host wrote about why, when its file is one that says so.
    private static AddonStatus DecideService(in Facts f)
    {
        var s = DecideServiceState(f);
        return s.State is AddonState.Standalone or AddonState.Stopped
            && f.Host is { Phase: AddonProtocol.PhaseRefused or AddonProtocol.PhaseStopped, Message: { Length: > 0 } message }
            ? s with { HostMessage = message }
            : s;
    }

    private static AddonStatus DecideServiceState(in Facts f)
    {
        if (f.LastExit == AddonProtocol.ExitStandalone && !f.HostAlive) return new(AddonState.Standalone);
        if (f.HostAlive && f.Host is { } h)
            switch (h.Phase)
            {
                case AddonProtocol.PhaseRunning:
                    return new(AddonState.Running);
                case AddonProtocol.PhaseRefused:
                    return new(h.Reason == AddonProtocol.ReasonStandalone ? AddonState.Standalone : AddonState.Stopped);
            }
        if (f.HostAlive || f.Waiting) return new(AddonState.Starting);
        return new(f.Failed || f.Started ? AddonState.Stopped : AddonState.Starting);
    }

    internal static AddonStatus Decide(in Facts f)
    {
        var s = DecideState(f);
        return s.State == AddonState.Download && f.PortingHost ? s with { PortingHost = true } : s;
    }

    private static AddonStatus DecideState(in Facts f)
    {
        if (!f.Offered) return new(AddonState.Dev);
        if (!f.Shipped) return new(AddonState.NotShipped);
        if (f.Broken) return new(AddonState.Broken);
        if (!f.On) return new(AddonState.Off);
        if (f.Skipped && !f.Started) return new(AddonState.Skipped);
        if (f.Service) return DecideService(f);
        // also while a try again waits: after 14 (AddonRunner.DownloadRetry) the page keeps saying why
        if (f.LastExit is { } code && AddonProtocol.IsFinal(code) && !f.HostAlive) return new(FromCode(code, f.Host?.Reason));
        if (f.HostAlive && f.Host is { } h)
        {
            if (h.SafeMode) return new(AddonState.SafeMode);
            switch (h.Phase)
            {
                case AddonProtocol.PhaseSymbols:
                    return new(AddonState.Starting, h.Progress is { Total: > 0 } p ? (int)Math.Clamp(p.Done * 100 / p.Total, 0, 100) : -1);
                case AddonProtocol.PhaseRunning:
                    // These paths have no runtime in Explorer.
                    if (f.Taskbar && h.Reason == AddonProtocol.ReasonOwn) return new(AddonState.Running, -1, RunningNote.Own);
                    if (f.Taskbar && h.Reason == AddonProtocol.ReasonNative) return new(AddonState.Running, -1, RunningNote.Native);
                    if (h.Reason == AddonProtocol.ReasonStandIn) return new(AddonState.Running, -1, RunningNote.StandIn);
                    if (h.Reason == AddonProtocol.ReasonWidget) return new(AddonState.Running, -1, RunningNote.Widget);
                    // the runtime's file speaks for the explorer the host loaded into, not for one that came before it
                    return f.Runtime is { State: "running" } r && r.Pid == h.Loaded?.Pid ? new(AddonState.Running, -1, NoteOf(h)) : new(AddonState.Starting);
                case AddonProtocol.PhaseFailed:
                    return new(FromReason(h.Reason));
            }
        }
        if (f.HostAlive || f.Waiting) return new(AddonState.Starting);
        if (f.Failed) return new(AddonState.Stopped);
        if (f.Host is { SafeMode: true }) return new(AddonState.SafeMode);
        if (f.Host is { Phase: AddonProtocol.PhaseFailed } failed) return new(FromReason(failed.Reason));
        return new(f.Started ? AddonState.Stopped : AddonState.Starting); // not started yet this run: it is about to
    }

    /// A code the protocol adds later gets its line here, an AddonState and a status text, and joins IsFinal when the user
    /// has to act before a start can work; until then it reads as Stopped.
    /// 14 says more through the host's reason (a host before porting only ever writes "download" for it).
    private static AddonState FromCode(int code, string? reason) => code switch
    {
        AddonProtocol.ExitCrashes => AddonState.SafeMode,
        AddonProtocol.ExitNoSymbols => AddonState.NoSymbols,
        AddonProtocol.ExitWindhawk => AddonState.Windhawk,
        AddonProtocol.ExitBlocked => AddonState.Blocked,
        AddonProtocol.ExitDownload => reason is AddonProtocol.ReasonPdbMissing or AddonProtocol.ReasonPortCrashed ? FromReason(reason) : AddonState.Download,
        AddonProtocol.ExitRestart => AddonState.Restart,
        _ => AddonState.Stopped,
    };

    private static AddonState FromReason(string? reason) => reason switch
    {
        AddonProtocol.ReasonCrashes => AddonState.SafeMode,
        AddonProtocol.ReasonNoSymbols => AddonState.NoSymbols,
        AddonProtocol.ReasonWindhawk => AddonState.Windhawk,
        AddonProtocol.ReasonBlocked => AddonState.Blocked,
        AddonProtocol.ReasonDownload => AddonState.Download,
        AddonProtocol.ReasonPdbMissing => AddonState.PdbMissing,
        AddonProtocol.ReasonPortCrashed => AddonState.PortCrashed,
        AddonProtocol.ReasonRestart => AddonState.Restart,
        _ => AddonState.Stopped,
    };

    /// A module left unhooked matters more than where the symbols came from.
    private static RunningNote NoteOf(HostState h) =>
        h.Reason == AddonProtocol.ReasonDegraded ? RunningNote.Degraded : h.SymbolsSource == "ported" ? RunningNote.Ported : RunningNote.None;
}
