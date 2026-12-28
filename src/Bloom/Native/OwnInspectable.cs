using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// IInspectable's three methods for the COM objects Bloom makes itself and hands to Windows Runtime classes (GlassEffect,
/// SheetSurround): no interface is named, the class has no name, and the trust is the base one.
internal static unsafe class OwnInspectable
{
    /// Slots 3–5 of an object's vtable, after IUnknown's.
    public static void Fill(IntPtr* table)
    {
        table[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint*, Guid**, int>)&GetIids;
        table[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&GetRuntimeClassName;
        table[5] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int*, int>)&GetTrustLevel;
    }

    private const int S_OK = 0, E_POINTER = unchecked((int)0x80004003);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetIids(IntPtr self, uint* count, Guid** iids)
    {
        if (count == null || iids == null) return E_POINTER;
        *count = 0;
        *iids = null;
        return S_OK;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetRuntimeClassName(IntPtr self, IntPtr* name)
    {
        if (name == null) return E_POINTER;
        *name = IntPtr.Zero; // the empty string
        return S_OK;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetTrustLevel(IntPtr self, int* level)
    {
        if (level == null) return E_POINTER;
        *level = 0; // BaseTrust
        return S_OK;
    }
}
