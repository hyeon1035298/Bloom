using System;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Security;
using Bloom.Addons;
using Bloom.Native;
using Microsoft.Win32.SafeHandles;

namespace Bloom.App;

/// A usage page that a bar launched, where the bar also belongs to the host this Bloom started.
/// Window classes only locate those processes. Both owners must vouch for the live child they created.
internal sealed class TaskbarPage : IDisposable
{
    private const uint WhichBar = 0x8000 + 84, OwnsPage = 0x8000 + 85;
    private const uint TimeoutMs = 200;
    private readonly TaskbarRun run;
    private readonly int page, bar;
    private readonly IntPtr hostWindow, barWindow;
    private readonly SafeProcessHandle pageHandle, barHandle;

    private TaskbarPage(TaskbarRun run, int page, int bar, IntPtr hostWindow, IntPtr barWindow,
        SafeProcessHandle pageHandle, SafeProcessHandle barHandle)
    {
        this.run = run;
        this.page = page;
        this.bar = bar;
        this.hostWindow = hostWindow;
        this.barWindow = barWindow;
        this.pageHandle = pageHandle;
        this.barHandle = barHandle;
    }

    private static TaskbarRun? Current()
    {
        try
        {
            if (!AddonHub.Offered || AddonHub.SkippedByShift || AddonHub.All.Count == 0) return null;
            var addon = AddonHub.Taskbar;
            return addon.DirectTaskbar is { } root && addon.Values is { } values &&
                TaskbarMode.PillHost(values.TaskbarRoute, addon.Status()) ? root : null;
        }
        catch (Exception e) when (Unavailable(e))
        {
            return null;
        }
    }

    internal static int Ask(IntPtr window, int pid, uint message, int argument = 0) =>
        TaskbarWindows.Owned(window, (uint)pid) && Win32.SendMessageTimeout(window, message, argument, IntPtr.Zero,
            Win32.SMTO_ABORTIFHUNG | Win32.SMTO_ERRORONEXIT, TimeoutMs, out var answer) != IntPtr.Zero &&
        TaskbarWindows.Owned(window, (uint)pid) && answer.ToInt64() is > 0 and <= int.MaxValue ? (int)answer : 0;

    private static SafeProcessHandle Hold(int pid) =>
        new(Win32.OpenProcess(0x101000 /* SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION */, false, pid), true);

    // These handles have SYNCHRONIZE: waiting also distinguishes a process that exited with STILL_ACTIVE.
    private const uint WaitTimeout = 258;
    private static bool Alive(SafeProcessHandle process) =>
        !process.IsInvalid && !process.IsClosed && Win32.WaitForSingleObject(process.DangerousGetHandle(), 0) == WaitTimeout;

    internal static TaskbarPage? From(NamedPipeServerStream pipe) => Verify(pipe, Current());

    internal static TaskbarPage? Verify(NamedPipeServerStream pipe, TaskbarRun? run)
    {
        SafeProcessHandle? client = null, taskbar = null;
        try
        {
            if (Win32.PipeClient(pipe.SafePipeHandle) is not uint id || id is 0 or > int.MaxValue ||
                run is null || !run.Live() || !TaskbarWindows.Matches(run.HostId, TaskbarRun.Host, run)) return null;
            client = Hold((int)id);
            if (!Alive(client) || !TaskbarWindows.Matches((int)id, TaskbarRun.Page, run)) return null;
            var host = TaskbarWindows.HostWindow(run.HostId);
            int bar = Ask(host, run.HostId, WhichBar);
            if (bar == 0) return null;
            taskbar = Hold(bar);
            long started = Win32.ProcessStarted(taskbar);
            if (!Alive(taskbar) || started < run.Started || Win32.ProcessStarted(client) < started ||
                !TaskbarWindows.Matches(bar, AddonProtocol.StandInExe, run)) return null;
            var proof = new TaskbarPage(run, (int)id, bar, host, TaskbarWindows.BarWindow(bar), client, taskbar);
            if (!proof.SameFamily() || Win32.PipeClient(pipe.SafePipeHandle) != id) return null;
            client = taskbar = null; // the proof owns them now
            return proof;
        }
        catch (Exception e) when (Unavailable(e))
        {
            return null;
        }
        finally
        {
            client?.Dispose();
            taskbar?.Dispose();
        }
    }

    internal bool Live() => Current() == run && SameFamily();

    internal bool SameFamily()
    {
        try
        {
            return Alive(pageHandle) && Alive(barHandle) && run.Live() &&
                Ask(hostWindow, run.HostId, WhichBar) == bar && Ask(barWindow, bar, OwnsPage, page) == 1 &&
                Alive(pageHandle) && Alive(barHandle) && run.Live();
        }
        catch (Exception e) when (Unavailable(e))
        {
            return false;
        }
    }

    private static bool Unavailable(Exception e) =>
        e is Win32Exception or InvalidOperationException or SecurityException or UnauthorizedAccessException or IOException or InvalidDataException;

    public void Dispose()
    {
        pageHandle.Dispose();
        barHandle.Dispose();
    }
}
