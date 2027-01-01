using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Bloom.Core;
using Bloom.Native;
using Bloom.WinKey;

namespace Bloom.Search;

/// 내장 Everything: voidtools' Everything, shipped beside Bloom.exe (Everything\Everything.exe), run as a named instance
/// (`-instance Bloom`; a dev copy under its own Paths.InstanceId) in a process of its own. It runs from a copy in the local
/// data folder (an update can swap the install folder while it runs) with its settings and index beside that copy, is
/// started through a short-lived Bloom process (RunDetached) so Bloom is not its parent, is found again by its window
/// class or its mutex, and is ended with its own `-exit` (it saves the index first); forced only when that fails.
/// Bloom asks it for files over the same IPC as the user's Everything (EverythingClient). Every call that touches files or
/// processes runs off the UI thread; one at a time.
internal sealed class EmbeddedEverything
{
    /// `Bloom.exe --everything-run <Everything.exe> <args…>`: RunDetached.
    public const string RunArg = "--everything-run";

    /// Test switch, read only by a dev copy (`--data`): `embedded` runs this instance beside a running Everything of the
    /// user and asks it first; `folders` does the same and indexes as on a PC without Bloom's service.
    public const string ForceVariable = "BLOOM_EVERYTHING";

    public enum Force { None, Embedded, Folders }

    /// The hidden window every Everything has for its IPC; a named instance's has its name after it.
    public const string NotifyClassBase = "EVERYTHING_TASKBAR_NOTIFICATION";

    public static string NotifyClass(string? instance) => instance is null ? NotifyClassBase : $"{NotifyClassBase}_({instance})";

    /// Everything 1.5 alpha runs as this instance by default; its 64-bit program has its own file name.
    public const string AlphaInstance = "1.5a";

    public const string AlphaExeName = "Everything64.exe";

    /// A named instance's search window.
    public static string SearchClass(string instance) => $"EVERYTHING_({instance})";

    /// Made as soon as the instance starts, before its windows.
    public static string MutexName(string instance) => $@"Local\EVERYTHING_MUTEX_({instance})";

    public static Force Forced(string? value, bool dev)
    {
        if (!dev || value is null) return Force.None;
        if (string.Equals(value.Trim(), "embedded", StringComparison.OrdinalIgnoreCase)) return Force.Embedded;
        return string.Equals(value.Trim(), "folders", StringComparison.OrdinalIgnoreCase) ? Force.Folders : Force.None;
    }

    /// Runs while 파일도 함께 찾기 and its own switch are on and the user's Everything isn't running (the test switch: even
    /// while it is).
    public static bool ShouldRun(bool filesInRoot, bool on, bool userRunning, Force force) => filesInRoot && on && (!userRunning || force != Force.None);

    /// The Everything instances that answer before this copy's own (`own`), in order: the user's (the default instance,
    /// null, then Everything 1.5 alpha's) and, for a dev copy, the installed Bloom's embedded one, so a dev or test run
    /// uses it instead of indexing every drive a second time.
    public static string?[] OtherInstances(string own) =>
        string.Equals(own, Paths.InstalledInstanceId, StringComparison.OrdinalIgnoreCase) ? [null, AlphaInstance] : [null, AlphaInstance, Paths.InstalledInstanceId];

    /// Where a file query goes, in order: OtherInstances, then this one; the test switch puts this one first.
    public static string[] QueryOrder(string instance, bool ownFirst)
    {
        var others = OtherInstances(instance).Select(NotifyClass);
        return ownFirst ? [NotifyClass(instance), .. others] : [.. others, NotifyClass(instance)];
    }

    /// NTFS volumes through Bloom's service (EverythingSetup.ServiceName) when it runs; else (or with the `folders` test
    /// switch) the user folder. Never through another Everything's service.
    public static bool UsesService(ServiceState service, Force force) => service.Running && force != Force.Folders;

    public static string[] StartArgs(string instance, string ini, string db) => ["-instance", instance, "-startup", "-config", ini, "-db", db];

    /// Its search window with `query` (none: as it was left); starts the instance with these files when it isn't running.
    public static string[] SearchArgs(string instance, string ini, string db, string query) =>
        query.Length > 0 ? ["-instance", instance, "-config", ini, "-db", db, "-search", query] : ["-instance", instance, "-config", ini, "-db", db];

    /// The search window with `query` of the Everything that answers instead of this one; `instance`: the one of
    /// OtherInstances that runs (null: the default). The user's own program opens its default instance by itself; the
    /// installed Bloom's run copy is told its instance.
    public static string[] UserSearchArgs(string? instance, string query)
    {
        string[] search = query.Length > 0 ? ["-search", query] : [];
        return instance is null || instance == AlphaInstance ? search : ["-instance", instance, .. search];
    }

    public static string[] ExitArgs(string instance) => ["-instance", instance, "-exit"];

    public enum CopyStep { Keep, Copy, Missing }

    /// The run copy is used when it is the exe Bloom ships, taken again from the install folder when it isn't (an update
    /// brought another Everything, or it is new), and nothing runs when the shipped one isn't it either.
    public static CopyStep RunCopy(string? runHash, string? shippedHash) =>
        string.Equals(runHash, EverythingSetup.ExeSha256, StringComparison.OrdinalIgnoreCase) ? CopyStep.Keep
        : string.Equals(shippedHash, EverythingSetup.ExeSha256, StringComparison.OrdinalIgnoreCase) ? CopyStep.Copy
        : CopyStep.Missing;

    /// '모든 드라이브 빠르게 찾기' is offered to an account that can approve as administrator (ElevatedWinKey.Offered),
    /// while the embedded one is switched on (`on`) and the user's own Everything isn't running (it is the one that
    /// answers), and while Bloom's service (`service`) is not installed, or installed but stopped (the helper starts it
    /// again).
    public static bool OfferAllDrives(bool canElevate, ServiceState service, bool shipped, bool on, bool userRunning) =>
        canElevate && shipped && on && !userRunning && !service.Running;

    /// The elevated helper's arguments when Bloom is uninstalled (one UAC prompt): the Win-key helper, and Bloom's
    /// service (`service`) or the folder of its copy when either is there. Only an installed Bloom that offers
    /// '모든 드라이브 빠르게 찾기' (`offered`: never a dev copy) removes them. Null: nothing to remove.
    public static string? RemovalArgs(bool winKeyHelper, bool offered, ServiceState service, bool folderThere)
    {
        var verbs = new List<string>();
        if (winKeyHelper) verbs.Add("--remove");
        if (offered && (service.Installed || folderThere)) verbs.Add(EverythingSetup.RemoveArg);
        return verbs.Count == 0 ? null : string.Join(' ', verbs);
    }

    /// A file that is in what the instance indexes on any PC: once a search finds it, the index is built.
    public static string Probe(bool service, string home, string windows) =>
        "\"" + (service ? Path.Combine(windows, "explorer.exe") : Path.Combine(home, "NTUSER.DAT")) + "\"";

    public static bool IsEverythingExe(string path) => Path.GetFileName(path) is var name
        && (string.Equals(name, EverythingSetup.ExeName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, AlphaExeName, StringComparison.OrdinalIgnoreCase));

    // ── the instance ────────────────────────────────────────────────────────────────────────────
    /// Its folder in the local data folder: the run copy, the ini and the index (every file name on the PC).
    public const string FolderName = "everything";

    public readonly string Instance, Dir, Exe, Ini, Db, ShippedExe;
    private readonly object gate = new();
    private long startedAt; // when a start was last asked for (0: none): its process may not have made its mutex yet
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(5);
    private volatile bool closed; // this Bloom is ending: nothing starts again
    private bool waitedForService;

    /// How long the first start waits for Bloom's service, installed but not running yet (AwaitService).
    private static readonly TimeSpan ServiceWait = TimeSpan.FromSeconds(20);

    public EmbeddedEverything(string instance, string local, string appDir)
    {
        Instance = instance;
        Dir = Path.Combine(local, FolderName);
        Exe = Path.Combine(Dir, EverythingSetup.ExeName);
        Ini = Path.Combine(Dir, "Everything.ini");
        Db = Path.Combine(Dir, "Everything.db");
        ShippedExe = EverythingSetup.Shipped(appDir);
    }

    /// Bloom has the exe (a build without it has no embedded Everything).
    public bool Available => File.Exists(ShippedExe);

    public bool Running => Win32.FindWindow(NotifyClass(Instance), null) != IntPtr.Zero || Held(Instance);

    /// How long its IPC window may take to answer before it counts as not answering.
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);

    /// Looks in a row that found it not answering before the guard starts it again (RestartIfStuck): more for one that
    /// works meanwhile. It takes in the changes of a folder deleted or moved with a great many files, one by one, and
    /// answers again when it is through. Ending it then loses the index, and a new one reads the file table of every drive
    /// and keeps several cores busy for minutes.
    public const int StuckLooks = 2, BusyLooks = 8;

    private int stuckLooks;
    private TimeSpan? usedAtLook; // its processor time at the last look that found it not answering

    /// `looks` in a row found no answer; `works`: it used the processor since the last one.
    public static bool GivenUp(int looks, bool works) => looks >= (works ? BusyLooks : StuckLooks);

    /// The processor time of the instance's process, null when it can't be read.
    private TimeSpan? Used()
    {
        if (Win32.GetWindowThreadProcessId(Win32.FindWindow(NotifyClass(Instance), null), out uint pid) == 0) return null;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return p.TotalProcessorTime;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null; // ended meanwhile
        }
    }

    /// It used the processor since `before` for longer than a process that only waits does.
    private bool Works(TimeSpan? before) => before is { } then && Used() is { } now && now - then > TimeSpan.FromMilliseconds(250);

    /// The instances this Bloom started so far. An index found by one is not the next one's (Host.EverythingIndexed).
    public int Starts => Volatile.Read(ref starts);

    private int starts;

    /// `window`'s thread takes its messages: a stuck Everything keeps its window (so it counts as Running) but answers
    /// no search, no `-search` and no `-exit`. No window: nothing to ask.
    public static bool Answers(IntPtr window, TimeSpan wait) =>
        window == IntPtr.Zero || Win32.SendMessageTimeout(window, Win32.WM_NULL, IntPtr.Zero, IntPtr.Zero, Win32.SMTO_ABORTIFHUNG, (uint)wait.TotalMilliseconds, out _) != IntPtr.Zero;

    private bool Stuck => !Answers(Win32.FindWindow(NotifyClass(Instance), null), AnswerWait);

    /// The guard's look: started again once GivenUp says so. True when it was.
    /// `indexed`: its index is built; one still building it is left to finish (Host.WatchIndex gives that up).
    public bool RestartIfStuck(Force force, bool indexed)
    {
        lock (gate)
        {
            if (closed || !indexed || Starting || !Stuck)
            {
                if (stuckLooks > 1) Log.Write($"everything: answers again after {stuckLooks} looks");
                stuckLooks = 0;
                usedAtLook = null;
                return false;
            }
            bool works = Works(usedAtLook);
            usedAtLook = Used();
            if (!GivenUp(++stuckLooks, works)) return false;
            stuckLooks = 0;
            usedAtLook = null;
            Log.Write($"everything: not answering{(works ? ", busy for too long" : "")}, started again");
            return EndStuck() && StartHeld(force);
        }
    }

    /// The stuck instance ended (its `-exit` goes unanswered, so StopInstance ends it by force); the next start is not
    /// held back as one just asked for. Under the gate.
    private bool EndStuck()
    {
        if (!StopInstance(Instance, TimeSpan.FromSeconds(5))) return false;
        startedAt = 0;
        return true;
    }

    /// A start was just asked for: its process may not have made its mutex yet.
    public bool Starting => Interlocked.Read(ref startedAt) is var at && at != 0 && Environment.TickCount64 - at < (long)StartGrace.TotalMilliseconds;

    /// What it indexes: NTFS volumes through the service (else the user folder), as its settings file says when this
    /// Bloom found it running.
    public bool ServiceMode
    {
        get
        {
            if (serviceMode is { } known) return known;
            try
            {
                return (serviceMode = File.Exists(Ini) && File.ReadAllText(Ini).Contains("service_pipe_name=" + EverythingSetup.ServicePipe, StringComparison.Ordinal)).Value;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private bool? serviceMode;

    /// The user folder even while the service runs: set when an index through the service found nothing (Host.WatchIndex);
    /// until this Bloom ends or '모든 드라이브 빠르게 찾기' is done again.
    public bool FoldersOnly;

    /// Temporary and generated folders (EverythingIni.Work) are indexed too (Settings.EverythingWork); read at a start.
    public volatile bool Work;

    /// Its state moved (started, indexed, stopped, counted): 설정 › 런처's line follows. The UI thread's.
    public static event Action? Changed;

    public static void RaiseChanged() => Changed?.Invoke();

    /// Started unless it runs (or was just asked to start): the run copy checked, the settings written, then the instance.
    public bool Start(Force force)
    {
        AwaitService(force);
        lock (gate)
        {
            return StartHeld(force);
        }
    }

    private bool StartHeld(Force force)
    {
        if (closed) return false;
        if (Running || Starting) return true;
        return Prepare(force) && Begin(StartArgs(Instance, Ini, Db));
    }

    /// At sign-in the service manager may still be starting Bloom's service: this Bloom's first start
    /// waits for it (up to ServiceWait) before the settings are written, so an index of the NTFS volumes is not given up
    /// for the user folder. Outside the gate: a quit meanwhile is not held up.
    private void AwaitService(Force force)
    {
        if (waitedForService || FoldersOnly || force == Force.Folders || Running) return;
        waitedForService = true;
        var clock = Stopwatch.StartNew();
        for (var s = EverythingSetup.Service(); s.Installed && !s.Running && !closed && clock.Elapsed < ServiceWait; s = EverythingSetup.Service())
            Thread.Sleep(500);
        if (clock.Elapsed > TimeSpan.FromSeconds(1)) Log.Write($"everything: waited {clock.Elapsed.TotalSeconds:0} s for the service");
    }

    /// Its search window with `query` (none: as it was): asked of the running instance, or started with it. `indexed`: as
    /// in RestartIfStuck.
    public bool Open(string query, Force force, bool indexed)
    {
        lock (gate)
        {
            if (closed) return false;
            if (Running)
            {
                var used = Used();
                // one that works through a great many changes shows it when it is done (RestartIfStuck)
                if (!indexed || !Stuck || Works(used)) return Detached(Exe, SearchArgs(Instance, Ini, Db, query));
                // its window would never show: started again with the search instead
                Log.Write("everything: not answering, started again for its window");
                stuckLooks = 0;
                if (!EndStuck()) return false;
            }
            return Prepare(force) && Begin(SearchArgs(Instance, Ini, Db, query));
        }
    }

    /// Ended (StopInstance) and, when it ran, started again with settings written anew (the service came or went).
    public bool Restart(Force force)
    {
        lock (gate)
        {
            if (closed || !StopInstance(Instance, TimeSpan.FromSeconds(5))) return false;
            startedAt = 0;
            return StartHeld(force);
        }
    }

    /// It indexes the user folder though the service runs now (the service came up after it started): started again on
    /// the NTFS volumes. False: nothing moved.
    public bool FollowService(Force force)
    {
        lock (gate)
        {
            if (closed || ServiceMode || !Running || !Plan(force).Service) return false;
            Log.Write("everything: the service runs now, starting again on the NTFS volumes");
            if (!StopInstance(Instance, TimeSpan.FromSeconds(5))) return false;
            startedAt = 0;
            return StartHeld(force);
        }
    }

    /// `forGood`: this Bloom is ending, so no start asked before or after this one brings it back.
    public bool Stop(TimeSpan wait, bool forGood = false)
    {
        if (forGood) closed = true; // before the gate: a start waiting for the service gives up
        lock (gate)
        {
            bool starting = Starting;
            startedAt = 0;
            return StopInstance(Instance, wait, starting);
        }
    }

    private bool Begin(string[] args)
    {
        if (!Detached(Exe, args)) return false;
        startedAt = Environment.TickCount64;
        Interlocked.Increment(ref starts);
        Log.Write($"everything: started ({(ServiceMode ? "service" : "user folder")})");
        return true;
    }

    /// The run copy is the exe Bloom ships and the settings say what to index now. Never while it runs (Everything writes
    /// its settings over the file when it ends).
    private bool Prepare(Force force)
    {
        try
        {
            switch (RunCopy(Hash(Exe), Hash(ShippedExe)))
            {
                case CopyStep.Copy:
                    Directory.CreateDirectory(Dir);
                    File.Copy(ShippedExe, Exe, true);
                    if (!EverythingSetup.HashMatches(Exe)) return false;
                    break;
                case CopyStep.Missing:
                    Log.Write("everything: the shipped exe is missing or not the one Bloom ships");
                    return false;
            }
            var plan = Plan(force);
            if (!Work)
                plan = plan with
                {
                    Excludes = [.. plan.Excludes, .. EverythingIni.Work(plan.Volumes.Select(v => v.Path), Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))],
                };
            string? old = File.Exists(Ini) ? File.ReadAllText(Ini) : null;
            string now = EverythingIni.Merge(old, plan);
            if (now != old) File.WriteAllText(Ini, now, new UTF8Encoding(false));
            serviceMode = plan.Service;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("everything: prepare", e);
            return false;
        }
    }

    private EverythingIni.Plan Plan(Force force)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (FoldersOnly || !UsesService(EverythingSetup.Service(), force)) return EverythingIni.Folders(Instance, home);
        var volumes = NtfsVolumes();
        if (volumes.Count == 0) return EverythingIni.Folders(Instance, home);
        string[] profiles = [];
        try
        {
            if (Path.GetDirectoryName(home) is { } users) profiles = Directory.GetDirectories(users);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("everything: profiles", e);
        }
        return EverythingIni.Service(Instance, volumes, home, profiles);
    }

    /// Every fixed NTFS volume with a drive letter: ("\\?\Volume{…}", "C:").
    private static List<(string Guid, string Path)> NtfsVolumes()
    {
        var list = new List<(string, string)>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady || d.DriveFormat != "NTFS") continue;
                string root = d.RootDirectory.FullName;
                if (VolumeGuid(root) is { } guid) list.Add((guid, root.TrimEnd('\\')));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a drive that went away while listed
            }
        }
        return list;
    }

    private static unsafe string? VolumeGuid(string root)
    {
        char* buf = stackalloc char[64];
        return GetVolumeNameForVolumeMountPointW(root, buf, 64) ? new string(buf).TrimEnd('\\') : null;
    }

    private static string? Hash(string file)
    {
        try
        {
            using var f = File.OpenRead(file);
            return Convert.ToHexString(SHA256.HashData(f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool Held(string instance)
    {
        try
        {
            if (!Mutex.TryOpenExisting(MutexName(instance), out var m)) return false;
            m.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // there, only not ours to open
        }
    }

    /// The named instance asked to save its index and end (`-exit`, from its own exe), waited for; ended by force only
    /// when it still runs after `wait`. One still starting (its mutex made but no window yet, or `starting`: a start was
    /// just asked, the go-between may not have started it) is waited for up to `wait` to show its window first. Needs
    /// nothing of Bloom's folders (the uninstaller's step runs before they are known). False when it still runs, or the
    /// window's program is not an Everything.
    public static bool StopInstance(string instance, TimeSpan wait, bool starting = false)
    {
        IntPtr w = Win32.FindWindow(NotifyClass(instance), null);
        if (w == IntPtr.Zero)
        {
            var clock = Stopwatch.StartNew();
            while (w == IntPtr.Zero && (starting || Held(instance)) && clock.Elapsed < wait)
            {
                Thread.Sleep(100);
                w = Win32.FindWindow(NotifyClass(instance), null);
            }
            if (w == IntPtr.Zero) return !Held(instance);
        }
        _ = Win32.GetWindowThreadProcessId(w, out uint pid);
        Process p;
        try
        {
            p = Process.GetProcessById((int)pid);
        }
        catch (ArgumentException)
        {
            return true; // ended meanwhile
        }
        using (p)
        {
            if (Win32.ProcessPath(pid) is not { } exe || !IsEverythingExe(exe)) return false;
            try
            {
                var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (string a in ExitArgs(instance)) psi.ArgumentList.Add(a);
                using var asking = Bloom.Ai.ChildProcess.Spawn(psi);
                asking?.WaitForExit(3000);
            }
            catch (Win32Exception)
            {
                // the exe can't be started: ended below
            }
            if (p.WaitForExit(wait)) return true;
            try
            {
                p.Kill();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                return p.HasExited;
            }
            return p.WaitForExit(TimeSpan.FromSeconds(2));
        }
    }

    /// `exe` with `args`, started by a Bloom process that ends at once (RunDetached): the program's parent is then gone,
    /// so Task Manager shows it on its own and not as part of Bloom. No job object, no borrowed parent.
    public static bool Detached(string exe, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            psi.ArgumentList.Add(RunArg);
            psi.ArgumentList.Add(exe);
            foreach (string a in args) psi.ArgumentList.Add(a);
            using var p = Bloom.Ai.ChildProcess.Spawn(psi);
            return p is not null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Error("everything: start", e);
            return false;
        }
    }

    /// `Bloom.exe --everything-run <exe> <args…>` (Program.Main, before anything else): an Everything.exe started with
    /// those arguments, and this process ends. 0 = started.
    public static int RunDetached(string[] args)
    {
        if (args.Length < 1 || !IsEverythingExe(args[0]) || !File.Exists(args[0])) return 2;
        try
        {
            var psi = new ProcessStartInfo(args[0]) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(args[0])! };
            foreach (string a in args.Skip(1)) psi.ArgumentList.Add(a);
            using var p = Bloom.Ai.ChildProcess.Spawn(psi); // nothing else runs in this process; the gate costs nothing
            return p is null ? 1 : 0;
        }
        catch (Win32Exception)
        {
            return 1;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern unsafe bool GetVolumeNameForVolumeMountPointW(string mountPoint, char* name, uint size);
}
