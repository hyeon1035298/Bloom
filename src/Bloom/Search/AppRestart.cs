using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Search;

/// Restart through the app's own shortcut, only after every window owner has actually exited. A hidden window or
/// a request to save is not an exit. Nothing here ends a process.
internal static class AppRestart
{
    internal enum End { Started, Prompt, Stopped, Failed }
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private const int CheckMs = 100;

    /// The running-app list knows the program, not a profile or arguments. Don't guess between shortcuts.
    internal static AppEntry? Shortcut(ProcGroup group, IReadOnlyList<AppEntry> apps) =>
        !group.Protected && !group.Self && group.Path is { } path && Processes.CanRestart(path) &&
        apps.Where(a => a.Source == "lnk" && a.Arguments is null && string.Equals(path, a.Target, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList() is [var only] ? only : null;

    public static bool Can(AppEntry app, IReadOnlyList<OpenWindow> windows) =>
        app.Source is "lnk" or "uwp" && app.Path.Length > 0 && windows.Count > 0 &&
        windows.All(w => !w.OtherDesktop && w.Exe is { Length: > 0 } exe && Processes.CanRestart(exe));

    /// Off the UI thread. Check the exact set again before closing anything: the actions menu may have stayed open.
    public static async Task<End> Run(AppEntry app, IReadOnlyList<AppEntry> apps, List<OpenWindow>? picked, ProcGroup? group)
    {
        var owners = new Dictionary<uint, Process>();
        try
        {
            if (app.Source != "uwp" && !File.Exists(app.Path)) return End.Failed;
            var windows = AppWindows.Of(app, apps, await OpenWindows.Refresh(includeOtherDesktops: true).ConfigureAwait(false));
            if (!Can(app, windows) || picked is not null && (windows.Count != picked.Count ||
                windows.Any(w => !picked.Exists(p => p.Handle == w.Handle && p.Exe == w.Exe)))) return End.Stopped;
            var handles = new List<(IntPtr Handle, uint Pid)>();
            foreach (var w in windows)
            {
                if (Win32.GetWindowThreadProcessId(w.Handle, out uint pid) == 0 || pid == Environment.ProcessId) return End.Stopped;
                if (!owners.TryGetValue(pid, out var owner))
                {
                    owners[pid] = owner = Process.GetProcessById((int)pid);
                    long started = Win32.ProcessStarted(owner.SafeHandle);
                    if (started == 0 || group is not null && !group.Pids.Contains(((int)pid, started))) return End.Stopped;
                }
                if (!string.Equals(Win32.ProcessPath(pid), w.Exe, StringComparison.OrdinalIgnoreCase)) return End.Stopped;
                if (Asking(w.Handle)) return End.Prompt;
                handles.Add((w.Handle, pid));
            }

            var clock = Stopwatch.StartNew();
            foreach (var (handle, pid) in handles)
            {
                if (!OpenWindows.Alive(handle)) continue;
                if (Win32.GetWindowThreadProcessId(handle, out uint now) == 0 || now != pid) return End.Stopped;
                if (Asking(handle)) return End.Prompt;
                if (OpenWindows.Close(handle) == WindowAnswer.Refused) return End.Failed;
            }
            bool Prompt() => handles.Exists(w => Win32.GetWindowThreadProcessId(w.Handle, out uint now) != 0 && now == w.Pid && Asking(w.Handle));
            var end = await Wait(() => owners.Values.All(p => p.HasExited), Prompt, () => clock.Elapsed,
                () => Launch.Start(app.Path)).ConfigureAwait(false);
            OpenWindows.Invalidate();
            return end;
        }
        catch (Exception e)
        {
            Log.Error("restart app", e);
            return End.Failed;
        }
        finally
        {
            foreach (var owner in owners.Values) owner.Dispose();
        }
    }

    // A modal dialog disables its owner. Never close the dialog on the app's behalf.
    private static bool Asking(IntPtr handle) => (Win32.GetWindowLongPtr(handle, -16 /* GWL_STYLE */).ToInt64() & 0x08000000 /* WS_DISABLED */) != 0;

    internal static async Task<End> Wait(Func<bool> exited, Func<bool> asking, Func<TimeSpan> elapsed, Func<Task<bool>> start)
    {
        while (elapsed() < Limit)
        {
            if (asking()) return End.Prompt;
            if (exited()) return await start().ConfigureAwait(false) ? End.Started : End.Failed;
            await Task.Delay(CheckMs).ConfigureAwait(false);
        }
        return End.Stopped;
    }
}
