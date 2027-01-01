using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Addons;

/// PillTaskbar's clicks on the taskbar's network, sound and battery cell, which are the system window's. The add-on looks
/// for this window at each press and leaves the press to Windows where it is not there or does not say that the system
/// window is on. The window of the song on the taskbar asks here for the mini player, the same way. UI thread only.
internal sealed class StatusCell : IDisposable
{
    /// The title of the window, and its property while the system window is on.
    internal const string Name = "Bloom.StatusCell";

    /// The property of the window while the mini player is on.
    internal const string Player = "Bloom.Player";

    /// COPYDATASTRUCT.dwData of a click, and of the word that opens the mini player, which has nothing with it.
    internal const int OpenAt = 1, OpenPlayer = 2;

    private static StatusCell? current;

    private readonly Func<bool> on;
    private readonly Action<StatusCellClick> clicked;
    private readonly Func<bool> playerOn;
    private readonly Action openPlayer;
    private readonly HwndSource window;

    internal IntPtr Handle => window.Handle;

    /// Host at start. A dev or QA copy leaves the taskbar's clicks alone.
    public static void Start(Action<StatusCellClick> clicked, Action openPlayer)
    {
        if (AddonHub.Offered) current ??= new StatusCell(() => Features.On("system"), clicked, () => Features.On("player"), openPlayer);
    }

    public static void Stop()
    {
        current?.Dispose();
        current = null;
    }

    internal StatusCell(Func<bool> on, Action<StatusCellClick> clicked, Func<bool> playerOn, Action openPlayer)
    {
        (this.on, this.clicked, this.playerOn, this.openPlayer) = (on, clicked, playerOn, openPlayer);
        window = new HwndSource(new HwndSourceParameters(Name) { ParentWindow = Win32.HWND_MESSAGE, Width = 0, Height = 0, WindowStyle = 0 });
        window.AddHook(OnMessage);
        Win32.ChangeWindowMessageFilterEx(window.Handle, Win32.WM_COPYDATA, 1 /* MSGFLT_ALLOW */, IntPtr.Zero); // explorer may run below an elevated Bloom
        Say();
        Settings.Saved += SayLater;
    }

    public void Dispose()
    {
        Settings.Saved -= SayLater;
        window.Dispose();
    }

    private void SayLater() => window.Dispatcher.BeginInvoke(DispatcherPriority.Background, Say);

    private void Say()
    {
        if (window.IsDisposed) return;
        foreach (var (name, isOn) in new[] { (Name, on()), (Player, playerOn()) })
        {
            if (isOn) Win32.SetProp(window.Handle, name, new IntPtr(1));
            else Win32.RemoveProp(window.Handle, name);
        }
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Win32.WM_COPYDATA || lParam == IntPtr.Zero) return IntPtr.Zero;
        handled = true;
        var data = Marshal.PtrToStructure<Win32.COPYDATASTRUCT>(lParam);
        if (data.dwData == new UIntPtr(OpenPlayer))
        {
            if (!playerOn()) return IntPtr.Zero;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Send, openPlayer);
            return new IntPtr(1);
        }
        if (data.dwData != new UIntPtr(OpenAt) || data.cbData != Marshal.SizeOf<StatusCellClick>()) return IntPtr.Zero;
        return new IntPtr(Take(Marshal.PtrToStructure<StatusCellClick>(data.lpData)) ? 1 : 0);
    }

    /// The add-on waits for the answer: what the click does comes after it. False: Windows' own panel is to open.
    private bool Take(StatusCellClick click)
    {
        if (!on() || click.IsLate(Win32.GetTickCount())) return false;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Send, () => clicked(click));
        return true;
    }
}
