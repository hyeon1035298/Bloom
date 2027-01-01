using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Addons;

/// A card may ask a running pill for its usage page and that page alone for a session.
/// Neither the session nor a command is left on disk or on a process command line.
internal static class OwnTaskbarChat
{
    private const int MaxId = 100; // bloom_link::kMaxIdLength
    private const uint Chat = 0x424C4348, AnswerMs = 1000;
    private const uint SendFlags = Win32.SMTO_BLOCK | Win32.SMTO_ABORTIFHUNG | Win32.SMTO_ERRORONEXIT;

    internal static bool Valid(string source, string id) =>
        source is "codex" or "claude" && id.Length is > 0 and <= MaxId &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static async Task<bool> Show(AddonValues values, string source, string id)
    {
        var addon = AddonHub.Taskbar;
        bool Ready() => AddonHub.Offered && addon.On && addon.QaStatus is null && ReferenceEquals(values, addon.Values) &&
            addon.Manifest?.Files.ContainsKey(TaskbarRun.Page) == true &&
            Settings.Current.NoticeClick == "taskbar" && TaskbarMode.OwnHost(values.TaskbarRoute, addon.Status()) && TaskbarChatSetup.Ready(addon);
        if (!Valid(source, id) || !Ready()) return false;
        Win32.GetCursorPos(out var point);
        var monitor = Win32.MonitorFromPoint(point, Win32.MONITOR_DEFAULTTONEAREST);
        var pill = TaskbarWindows.PillOn(addon, monitor);
        if (pill == IntPtr.Zero)
        {
            monitor = Win32.MonitorFromPoint(default, Win32.MONITOR_DEFAULTTOPRIMARY);
            pill = TaskbarWindows.PillOn(addon, monitor);
        }
        if (pill == IntPtr.Zero || Win32.GetWindowThreadProcessId(pill, out uint barPid) == 0) return false;
        using var bar = Win32.HoldProcess((int)barPid);
        var clock = Stopwatch.StartNew();
        bool Live() => clock.Elapsed < TaskbarCommands.AnswerWait && Win32.IsRunning(bar) && Ready() &&
            TaskbarWindows.Owned(pill, barPid) && TaskbarWindows.PillOn(addon, monitor) == pill;

        uint pagePid = (uint)await Ask(pill, barPid, "", Live).ConfigureAwait(true);
        if (pagePid == 0) return false;
        using var helper = Win32.HoldProcess((int)pagePid);
        // Reuse the page if open. A new page publishes its owner only after XAML has opened.
        while (clock.Elapsed < TaskbarCommands.AnswerWait && Win32.IsRunning(bar) && Win32.IsRunning(helper))
        {
            var page = TaskbarWindows.UsagePage(addon, pill, pagePid);
            if (page != IntPtr.Zero)
                return await Ask(page, pagePid, source + ":" + id,
                    () => Live() && Win32.IsRunning(helper) && TaskbarWindows.UsagePage(addon, pill, pagePid) == page).ConfigureAwait(true) == 1;
            if (!ReferenceEquals(values, addon.Values) || !addon.On || values.TaskbarRoute != TaskbarMode.Route.Own) break;
            await Task.Delay(50).ConfigureAwait(true);
        }
        return false;
    }

    // WM_COPYDATA's sender handle is only a claim. The receiver echoes the exact packet to this
    // one-use window, which confirms only the expected peer, while the click is still opted in.
    private static async Task<nint> Ask(IntPtr target, uint pid, string text, Func<bool> live)
    {
        if (!live()) return 0;
        using var reply = new HwndSource(new HwndSourceParameters("Bloom.TaskbarChat")
        {
            ParentWindow = Win32.HWND_MESSAGE,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        var sender = reply.Handle;
        nuint ticket = ((nuint)Chat << 32) | (uint)RandomNumberGenerator.GetInt32(int.MaxValue);
        bool accepted = false;
        IntPtr Confirm(IntPtr hwnd, int message, IntPtr from, IntPtr data, ref bool handled)
        {
            if (message != Win32.WM_COPYDATA || from != target || data == IntPtr.Zero || accepted) return IntPtr.Zero;
            handled = true;
            try
            {
                var answer = Marshal.PtrToStructure<Win32.COPYDATASTRUCT>(data);
                if (answer.dwData != ticket || answer.cbData != text.Length * sizeof(char) ||
                    (text.Length != 0 && (answer.lpData == IntPtr.Zero || Marshal.PtrToStringUni(answer.lpData, text.Length) != text)) ||
                    !live()) return IntPtr.Zero;
                accepted = true;
                return new IntPtr(1);
            }
            catch (Exception e)
            {
                Log.Error("taskbar chat confirmation", e);
                return IntPtr.Zero;
            }
        }
        HwndSourceHook hook = Confirm;
        reply.AddHook(hook);
        Win32.AllowSetForegroundWindow((int)pid);
        var result = await Task.Run(() =>
        {
            if (!TaskbarWindows.Owned(target, pid)) return IntPtr.Zero;
            var bytes = text.Length == 0 ? IntPtr.Zero : Marshal.StringToHGlobalUni(text);
            try
            {
                var packet = new Win32.COPYDATASTRUCT { dwData = ticket, cbData = text.Length * sizeof(char), lpData = bytes };
                return Win32.SendMessageTimeout(target, Win32.WM_COPYDATA, sender, ref packet, SendFlags, AnswerMs, out var answer) != IntPtr.Zero
                    ? answer : IntPtr.Zero;
            }
            finally
            {
                Marshal.FreeHGlobal(bytes);
            }
        }).ConfigureAwait(true);
        GC.KeepAlive(hook);
        return accepted ? result : 0;
    }
}
