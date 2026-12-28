using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.Native;

/// A delegate as Windows Runtime events take it, a TypedEventHandler<Sender, Args>: an object with one method beside
/// IUnknown's three, whose interface id depends on both types. One hand-made object serves them all, where a declared
/// interface would be needed for each.
internal static unsafe class WinRtHandler
{
    private struct Body
    {
        public IntPtr* Methods;
        public int Count;
        public Guid Iid;
        public IntPtr Told; // GCHandle of the Action
    }

    private static readonly Guid IUnknown = new("00000000-0000-0000-C000-000000000046");
    /// Windows may call it from any thread without a proxy.
    private static readonly Guid IAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");

    private static readonly IntPtr* Methods = MakeMethods();

    /// Held once for the caller, who lets go of it after handing it to the event. `told` gets the sender and the arguments,
    /// neither to be released, on a thread of Windows'.
    public static IntPtr Make(Guid iid, Action<IntPtr, IntPtr> told)
    {
        var body = (Body*)NativeMemory.Alloc((nuint)sizeof(Body));
        *body = new Body { Methods = Methods, Count = 1, Iid = iid, Told = GCHandle.ToIntPtr(GCHandle.Alloc(told)) };
        return (IntPtr)body;
    }

    private static IntPtr* MakeMethods()
    {
        var methods = (IntPtr*)NativeMemory.Alloc(4, (nuint)sizeof(IntPtr)); // lives as long as Bloom
        methods[0] = (IntPtr)(delegate* unmanaged[Stdcall]<Body*, Guid*, IntPtr*, int>)&QueryInterface;
        methods[1] = (IntPtr)(delegate* unmanaged[Stdcall]<Body*, uint>)&AddRef;
        methods[2] = (IntPtr)(delegate* unmanaged[Stdcall]<Body*, uint>)&Release;
        methods[3] = (IntPtr)(delegate* unmanaged[Stdcall]<Body*, IntPtr, IntPtr, int>)&Invoke;
        return methods;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int QueryInterface(Body* self, Guid* iid, IntPtr* made)
    {
        if (*iid != self->Iid && *iid != IUnknown && *iid != IAgileObject)
        {
            *made = IntPtr.Zero;
            return unchecked((int)0x80004002); // E_NOINTERFACE
        }
        Interlocked.Increment(ref self->Count);
        *made = (IntPtr)self;
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint AddRef(Body* self) => (uint)Interlocked.Increment(ref self->Count);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Release(Body* self)
    {
        int left = Interlocked.Decrement(ref self->Count);
        if (left == 0)
        {
            GCHandle.FromIntPtr(self->Told).Free();
            NativeMemory.Free(self);
        }
        return (uint)left;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Invoke(Body* self, IntPtr sender, IntPtr args)
    {
        try
        {
            ((Action<IntPtr, IntPtr>)GCHandle.FromIntPtr(self->Told).Target!)(sender, args);
        }
        catch (Exception e)
        {
            Core.Log.Error("Windows event", e); // nothing may be thrown into Windows
        }
        return 0;
    }
}
