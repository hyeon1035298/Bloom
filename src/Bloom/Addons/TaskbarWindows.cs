using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Bloom.Native;

namespace Bloom.Addons;

/// Window classes locate candidates. Layout may read any of this user's run copies, but a command
/// needs a current package in the same session. A pinned run narrows that to one exact folder.
internal static class TaskbarWindows
{
    private const string PillClass = "PillTaskbar.Own.Pill", IslandClass = "PillTaskbar.Own.Island";
    private const string ForwarderProperty = "PillTaskbar.Own";

    /// The pill of one monitor (zero when it has none) and the islands of every monitor, shown or not.
    public readonly record struct Found(IntPtr Pill, IReadOnlyList<IntPtr> Islands)
    {
        public static readonly Found None = new(IntPtr.Zero, []);
    }

    private static readonly Lazy<SecurityIdentifier?> Me = new(() =>
    {
        using var me = WindowsIdentity.GetCurrent();
        return me.User;
    });

    /// The windows of this taskbar for `monitor`, looked for now.
    public static Found Find(IntPtr monitor)
    {
        var asked = new Dictionary<uint, bool>(); // for this look only: a process number may be another program's later
        bool Ours(IntPtr window)
        {
            if (Win32.GetWindowThreadProcessId(window, out uint pid) == 0) return false;
            if (!asked.TryGetValue(pid, out bool ours)) asked[pid] = ours = Trusted(pid);
            return ours;
        }
        IntPtr pill = PillOn(monitor, Ours);
        var islands = Windows(IslandClass).Where(Ours).ToList();
        return pill == IntPtr.Zero && islands.Count == 0 ? Found.None : new Found(pill, islands);
    }

    /// Windows' own main taskbar, not the window this taskbar keeps under the same class; zero when there is none.
    public static IntPtr WindowsBar() => Windows("Shell_TrayWnd").FirstOrDefault(w => Win32.GetProp(w, ForwarderProperty) == IntPtr.Zero);

    /// PillBar.exe of a copy Bloom made of the add-on (<add-on's data folder>\<version>), run by this user.
    private static bool Trusted(uint pid)
    {
        var (user, path) = Win32.ProcessIdentity(pid);
        return user is not null && user == Me.Value && IsProgram(path, AddonStore.Default.DataDir(AddonProtocol.Id));
    }

    internal static bool IsProgram(string? path, string folder) =>
        string.Equals(Path.GetFileName(path), AddonProtocol.StandInExe, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(path)), folder, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<IntPtr> Windows(string windowClass)
    {
        for (IntPtr w = IntPtr.Zero; (w = Win32.FindWindowEx(IntPtr.Zero, w, windowClass, null)) != IntPtr.Zero;) yield return w;
    }

    private static IntPtr PillOn(IntPtr monitor, Func<IntPtr, bool> matches) =>
        Windows(PillClass).FirstOrDefault(w => TaskbarEdge.DeclaredMonitor(w) == monitor && matches(w));

    internal static bool Owned(IntPtr window, uint pid) => window != IntPtr.Zero &&
        Win32.GetWindowThreadProcessId(window, out uint process) != 0 && process == pid;

    // A pipe request has a bounded search even if other applications use the same class.
    private const int WindowLimit = 64;
    internal static IntPtr HostWindow(int pid) =>
        Windows("Bloom.Addon." + AddonProtocol.Id + ".Host").Take(WindowLimit).FirstOrDefault(w => Owned(w, (uint)pid));

    internal static IntPtr BarWindow(int pid) =>
        Windows("PillTaskbar.Own.Host").Take(WindowLimit).FirstOrDefault(w => Owned(w, (uint)pid));

    /// A missing independent pill is never a reason to ask a shell window.
    public static IntPtr WindowOn(Addon addon, IntPtr monitor)
    {
        if (monitor == IntPtr.Zero || !AddonHub.Offered || !addon.On || addon.QaStatus is not null || addon.Values is not { } values)
            return IntPtr.Zero;
        var route = values.TaskbarRoute;
        var status = addon.Status();
        if (TaskbarMode.WindowsHost(route, status)) return TaskbarEdge.WindowOn(monitor);
        return TaskbarMode.PillHost(route, status) ? PillOn(addon, monitor) : IntPtr.Zero;
    }

    internal static IntPtr PillOn(Addon addon, IntPtr monitor)
    {
        if (monitor == IntPtr.Zero || addon.Manifest is not { } manifest || !manifest.Files.ContainsKey(AddonProtocol.StandInExe))
            return IntPtr.Zero;

        return PillOn(monitor, w => Ours(w, addon.DataDir, manifest));
    }

    internal static IntPtr UsagePage(Addon addon, IntPtr pill, uint pagePid)
    {
        if (addon.Manifest is not { } manifest || !manifest.Files.ContainsKey(TaskbarRun.Page)) return IntPtr.Zero;
        foreach (var w in Windows("PillTaskbar.Own.Page"))
            if (Owned(w, pagePid) && Win32.GetProp(w, "Bloom.Popup.Open") == w &&
                Win32.GetProp(w, "Bloom.Usage.Pill") == pill && Ours(pagePid, addon.DataDir, manifest, TaskbarRun.Page)) return w;
        return IntPtr.Zero;
    }

    private static bool Ours(IntPtr window, string folder, AddonManifest manifest) =>
        Win32.GetWindowThreadProcessId(window, out uint pid) != 0 && Ours(pid, folder, manifest);

    /// A state file can survive a crash and even reuse of the bar's process id.
    internal static bool LiveBar(int pid, DateTime written, string folder, AddonManifest? manifest)
    {
        if (pid <= 0 || manifest is null || !manifest.Files.ContainsKey(AddonProtocol.StandInExe)) return false;
        using var handle = Win32.HoldProcess(pid);
        long started = Win32.ProcessStarted(handle);
        return started > 0 && started <= written.ToFileTimeUtc() && Ours((uint)pid, folder, manifest) && Win32.IsRunning(handle);
    }

    private static bool Ours(uint pid, string folder, AddonManifest manifest, string program = AddonProtocol.StandInExe)
    {
        try
        {
            return SessionPath(pid) is { } path && RunCopy(path, folder, manifest, program);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            return false;
        }
    }

    internal static bool RunCopy(string? path, string folder, AddonManifest manifest, string program = AddonProtocol.StandInExe)
    {
        bool Matches(string version) => string.Equals(path, Path.Combine(folder, version, program), StringComparison.OrdinalIgnoreCase);
        return Matches(manifest.Version) || Matches(AddonStore.SideName(manifest));
    }

    private static string? SessionPath(uint pid)
    {
        using var self = Process.GetCurrentProcess();
        if (Win32.ProcessSession(pid) != self.SessionId) return null;
        var (user, path) = Win32.ProcessIdentity(pid);
        using var me = WindowsIdentity.GetCurrent();
        return user is not null && user == me.User ? path : null;
    }

    internal static bool Matches(int pid, string program, TaskbarRun run) =>
        string.Equals(SessionPath((uint)pid), Path.Combine(run.Folder, program), StringComparison.OrdinalIgnoreCase);
}
