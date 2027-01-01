using System;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Native;
using Bloom.WinKey;

namespace Bloom.App;

/// A Win key pressed and released on its own opens the launcher instead of the Start menu
/// Win + any other key (Win+E, Win+Shift+S, …) behaves as before; Ctrl+Esc still opens Start.
/// The hook lives on its own thread with its own message loop: if it shared the UI thread, a busy
/// frame would stall everyone's typing and Windows would silently remove the hook. A PC with every
/// processor busy would do the same, so the thread goes ahead of all of them.
/// Blind while an elevated window has focus (UIPI): there the elevated helper takes the press when switched on
/// (ElevatedWinKey). Whichever hook takes a tap replays its release tagged, and the other one resyncs on it (WinTap).
internal sealed class WinKeyHook : IDisposable
{
    private const uint WM_APP_FIRE = Win32.WM_APP + 1;

    private readonly Action fired;
    private readonly WinTap tap = new();
    private readonly Lock lifetime = new();
    private volatile bool stopping;
    private Thread? thread;
    private uint threadId;
    private IntPtr hook;
    private Win32.HookProc? proc; // kept referenced so the GC never collects the callback

    public bool Active => hook != IntPtr.Zero;

    public WinKeyHook(Action fired) => this.fired = fired;

    public void Start()
    {
        if (thread is not null) return;
        // At sign-in the worker may still be starting when the wait ends.
        var ready = new TaskCompletionSource();
        thread = new Thread(() =>
        {
            Win32.NeverThrottleThisThread(); // the rest of Bloom may run in efficiency mode while hidden (EcoMode)
            Win32.UrgentThisThread();
            proc = OnKey;
            hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, proc, Win32.GetModuleHandle(null), 0);
            lock (lifetime)
                if (!stopping && hook != IntPtr.Zero) threadId = Win32.GetCurrentThreadId();
            ready.SetResult();
            if (hook == IntPtr.Zero) return;
            while (threadId != 0 && Win32.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
                if (msg.message == WM_APP_FIRE) Fire((byte)msg.wParam);
            lock (lifetime) threadId = 0;
            Win32.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        })
        { IsBackground = true, Name = "win-key" };
        thread.Start();
        ready.Task.Wait(2000);
    }

    private unsafe IntPtr OnKey(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = *(Win32.KBDLLHOOKSTRUCT*)lParam; // every key of the PC passes here: read in place, no marshalling
            int m = (int)wParam.ToInt64();
            bool down = m is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
            bool up = m is Win32.WM_KEYUP or Win32.WM_SYSKEYUP;
            if (tap.Key(k.vkCode, down, up, k.dwExtraInfo == WinKeyProtocol.OwnTag, Held))
            {
                // Swallow only a release queued for replay ahead of WM_QUIT. Otherwise Windows must see it go up.
                lock (lifetime)
                    if (!stopping && Win32.PostThreadMessage(threadId, WM_APP_FIRE, (IntPtr)k.vkCode, IntPtr.Zero))
                        return new IntPtr(1);
            }
        }
        return Win32.CallNextHookEx(hook, nCode, wParam, lParam);
    }

    private static bool Held(uint vk) => (Win32.GetAsyncKeyState((int)vk) & 0x8000) != 0;

    private static void Key(uint vk, bool up) => Win32.keybd_event((byte)vk, 0, up ? Win32.KEYEVENTF_KEYUP : 0, WinKeyProtocol.OwnTag);

    private void Fire(byte winVk)
    {
        Key(WinTap.VK_MASK, false);
        Key(WinTap.VK_MASK, true);
        Key(winVk, true);
        // our process injected the last input, so the UI thread may take the foreground
        if (!stopping) fired();
    }

    public void Dispose()
    {
        lock (lifetime)
        {
            stopping = true;
            if (threadId != 0) Win32.PostThreadMessage(threadId, Win32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
