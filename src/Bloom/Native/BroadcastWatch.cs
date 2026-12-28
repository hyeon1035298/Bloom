using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.Native;

/// Hands on the messages Windows sends to every top-level window, on a thread that lives as long as this. The window that
/// gets them is never shown; a message-only one would not be sent them. It is Windows' own and not WPF's, which leaves some
/// handles behind for every thread it ever had a window on.
internal sealed class BroadcastWatch : IDisposable
{
    private const uint WS_POPUP = 0x80000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const int GWLP_WNDPROC = -4;

    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr w, IntPtr l);

    private readonly Thread thread;
    private uint threadId;

    /// `told` runs on the window's own thread and may not throw: the message, wParam and lParam.
    public BroadcastWatch(Action<int, IntPtr, IntPtr> told)
    {
        using var ready = new ManualResetEventSlim();
        thread = new Thread(() =>
        {
            WindowProc proc = (hwnd, message, w, l) =>
            {
                told((int)message, w, l);
                return Win32.DefWindowProc(hwnd, message, w, l);
            };
            IntPtr window = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, "Static", null, WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Win32.SetWindowLongPtr(window, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(proc));
            threadId = Win32.GetCurrentThreadId(); // it has a queue now, for the message that ends it
            ready.Set();
            while (Win32.GetMessage(out var message, IntPtr.Zero, 0, 0) > 0) DispatchMessage(message);
            DestroyWindow(window);
            GC.KeepAlive(proc);
        })
        { IsBackground = true, Name = "Bloom broadcasts" };
        thread.Start();
        ready.Wait();
    }

    /// Returns once a call that is running has.
    public void Dispose()
    {
        Win32.PostThreadMessage(threadId, Win32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        if (Thread.CurrentThread != thread) thread.Join();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] private static extern IntPtr DispatchMessage(in Win32.MSG message);
}
