using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.Native;

/// One event of a Windows Runtime object, listened to until this is disposed. A call that began before that can still come
/// after it.
internal sealed unsafe class WinRtSubscription : IDisposable
{
    private IntPtr source;
    private readonly int remove;
    private readonly long token;

    /// `add` and `remove` are the slots of the event's two methods, `handler` the interface id of its delegate type. The
    /// source is held here too.
    public WinRtSubscription(IntPtr source, int add, int remove, Guid handler, Action<IntPtr, IntPtr> told)
    {
        IntPtr made = WinRtHandler.Make(handler, told);
        try
        {
            long given;
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, long*, int>)WinRt.Slot(source, add))(source, made, &given));
            token = given;
        }
        finally
        {
            Marshal.Release(made);
        }
        Marshal.AddRef(source);
        (this.source, this.remove) = (source, remove);
    }

    public void Dispose()
    {
        IntPtr held = Interlocked.Exchange(ref source, IntPtr.Zero);
        if (held == IntPtr.Zero) return;
        _ = ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)WinRt.Slot(held, remove))(held, token);
        Marshal.Release(held);
    }
}
