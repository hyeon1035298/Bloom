using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Native;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    // A click is for this appearance of the launcher, not a later one using the same HWND.
    // Older taskbars and a second --show keep using Program's original signal and startup grace.
    private const string StartProperty = "Bloom.Launcher.Start";
    private static readonly uint StartMessage = RegisterWindowMessage(StartProperty);
    private int startTurn = Random.Shared.Next(1, int.MaxValue);

    private void ListenForStart()
    {
        if (StartMessage == 0 || HwndSource.FromHwnd(Handle) is not { } source) return;
        source.AddHook(FromStart);
        MarkStartTurn();
    }

    private void MarkStartTurn()
    {
        if (StartMessage == 0 || Handle == IntPtr.Zero) return;
        startTurn = startTurn == int.MaxValue ? 1 : startTurn + 1;
        Win32.SetProp(Handle, StartProperty, startTurn);
    }

    private IntPtr FromStart(IntPtr hwnd, int message, IntPtr pill, IntPtr action, ref bool handled)
    {
        if ((uint)message != StartMessage) return IntPtr.Zero;
        handled = true;
        int turn = startTurn;
        if (pill == IntPtr.Zero || (action != turn && action != -turn)) return IntPtr.Zero;

        // A supplied HWND is not proof. Only ask the matching run copy on this desktop,
        // and consume the pill's own pending click for this exact window, turn and action.
        const uint ConfirmMs = 100;
        if (Win32.GetWindowThreadProcessId(pill, out var pid) == 0 ||
            TaskbarWindows.PillOn(AddonHub.Taskbar, TaskbarEdge.DeclaredMonitor(pill)) != pill ||
            Win32.SendMessageTimeout(pill, StartMessage, hwnd, action, Win32.SMTO_BLOCK | Win32.SMTO_ABORTIFHUNG | Win32.SMTO_ERRORONEXIT,
                ConfirmMs, out var answer) == IntPtr.Zero || answer != 1 ||
            !TaskbarWindows.Owned(pill, pid)) return IntPtr.Zero;

        // Let an outside press finish deactivating the group before considering a bring-forward.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (turn != startTurn || hwnd != Handle || host.Quitting) return;
            if (action < 0) Dismiss();
            else
            {
                if (!IsShowing || !IsActive) host.Summon();
                // A minimized, then dismissed HWND can still be iconic after WPF shows it as Normal.
                if (IsShowing && Win32.IsIconic(hwnd)) Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
            }
        });
        return IntPtr.Zero;
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);
}
