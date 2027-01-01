using System;
using System.Collections;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// All round a glass sheet but not the sheet, as a path composition can clip by (GlassSheet's shadows). Composition takes a
/// path as an object that hands over a Direct2D geometry (IGeometrySource2DInterop): a small COM object of our own instead
/// of Win2D's.
internal static unsafe class SheetSurround
{
    /// Further than a shadow reaches past a sheet, in physical pixels.
    private const float Far = 4096;

    /// The path (an ICompositionPath, owned by the caller) round a rounded rectangle of `size` with corners of `radius` and
    /// its own corner `at`, in physical pixels.
    public static IntPtr Path(Vector2 at, Vector2 size, float radius)
    {
        IntPtr source = wrappers.GetOrCreateComInterfaceForObject(new Source(Geometry(at, size, radius)), CreateComInterfaceFlags.None), asked = IntPtr.Zero, factory = IntPtr.Zero;
        try
        {
            asked = WinRt.As(source, IID_IGeometrySource2D);
            factory = WinRt.Factory("Windows.UI.Composition.CompositionPath", IID_ICompositionPathFactory);
            IntPtr path;
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Slot(factory, WinRt.First))(factory, asked, &path)); // Create(source)
            return path;
        }
        finally
        {
            foreach (var p in new[] { factory, asked, source })
                if (p != IntPtr.Zero) Marshal.Release(p);
        }
    }

    /// The same as Direct2D's geometry (an ID2D1PathGeometry, the caller's); slot numbers follow d2d1.h.
    private static IntPtr Geometry(Vector2 at, Vector2 size, float radius)
    {
        if (d2d == IntPtr.Zero) WinRt.Check(D2D1CreateFactory(1 /* multithreaded: composition may read a geometry from its own thread */, IID_ID2D1Factory, IntPtr.Zero, out d2d));
        IntPtr all = IntPtr.Zero, sheet = IntPtr.Zero, rest = IntPtr.Zero, sink = IntPtr.Zero;
        try
        {
            var (right, bottom) = (at.X + size.X, at.Y + size.Y);
            float* plane = stackalloc float[] { -Far, -Far, right + Far, bottom + Far };
            float* cut = stackalloc float[] { at.X, at.Y, right, bottom, radius, radius };
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, float*, IntPtr*, int>)WinRt.Slot(d2d, 5))(d2d, plane, &all)); // CreateRectangleGeometry
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, float*, IntPtr*, int>)WinRt.Slot(d2d, 6))(d2d, cut, &sheet)); // CreateRoundedRectangleGeometry
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)WinRt.Slot(d2d, 10))(d2d, &rest)); // CreatePathGeometry
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)WinRt.Slot(rest, 17))(rest, &sink)); // ID2D1PathGeometry.Open
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr, float, IntPtr, int>)WinRt.Slot(all, 11))(all, sheet, 3 /* exclude */, IntPtr.Zero, 0.25f /* flattening tolerance, Direct2D's default */, sink)); // ID2D1Geometry.CombineWithGeometry
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(sink, 9))(sink)); // Close
            IntPtr made = rest;
            rest = IntPtr.Zero;
            return made;
        }
        finally
        {
            foreach (var p in new[] { sink, rest, sheet, all })
                if (p != IntPtr.Zero) Marshal.Release(p);
        }
    }

    private static IntPtr d2d; // ID2D1Factory, kept for good

    private static readonly Guid IID_ID2D1Factory = new("06152247-6F50-465A-9245-118BFD3B6007");
    private static readonly Guid IID_ICompositionPathFactory = new("9C1E8C6A-0F33-4751-9437-EB3FB9D3AB07");
    private static readonly Guid IID_IGeometrySource2D = new("CAFF7902-670C-4181-A624-DA977203B845");
    private static readonly Guid IID_IGeometrySource2DInterop = new("0657AF73-53FD-47CF-84FF-C8492D2A80A3");
    private static readonly Guid IID_IInspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    private static readonly Guid IID_IAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");

    [DllImport("d2d1.dll")] private static extern int D2D1CreateFactory(int type, in Guid iid, IntPtr options, out IntPtr factory);

    /// The object handed to composition: the geometry, held until the path is gone.
    private sealed class Source(IntPtr geometry)
    {
        public readonly IntPtr Geometry = geometry;

        ~Source() => Marshal.Release(Geometry);
    }

    private static readonly Wrappers wrappers = new();

    /// IGeometrySource2D (and IInspectable), IGeometrySource2DInterop and IAgileObject.
    private sealed class Wrappers : ComWrappers
    {
        private static readonly ComInterfaceEntry* entries = Entries();
        private const int Count = 4;

        private static ComInterfaceEntry* Entries()
        {
            GetIUnknownImpl(out IntPtr qi, out IntPtr addRef, out IntPtr release);
            IntPtr* Table(int slots)
            {
                var t = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Wrappers), sizeof(IntPtr) * slots);
                (t[0], t[1], t[2]) = (qi, addRef, release);
                return t;
            }
            IntPtr* inspectable = Table(6);
            OwnInspectable.Fill(inspectable);
            IntPtr* interop = Table(5);
            interop[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&GetGeometry;
            interop[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)&TryGetGeometryUsingFactory;
            var e = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Wrappers), sizeof(ComInterfaceEntry) * Count);
            e[0] = new ComInterfaceEntry { IID = IID_IGeometrySource2D, Vtable = (IntPtr)inspectable };
            e[1] = new ComInterfaceEntry { IID = IID_IInspectable, Vtable = (IntPtr)inspectable };
            e[2] = new ComInterfaceEntry { IID = IID_IGeometrySource2DInterop, Vtable = (IntPtr)interop };
            e[3] = new ComInterfaceEntry { IID = IID_IAgileObject, Vtable = (IntPtr)Table(3) };
            return e;
        }

        protected override ComInterfaceEntry* ComputeVtables(object obj, CreateComInterfaceFlags flags, out int count)
        {
            count = Count;
            return entries;
        }

        protected override object CreateObject(IntPtr externalComObject, CreateObjectFlags flags) => throw new NotSupportedException();

        protected override void ReleaseObjects(IEnumerable objects) => throw new NotSupportedException();
    }

    private const int S_OK = 0, E_NOTIMPL = unchecked((int)0x80004001), E_POINTER = unchecked((int)0x80004003), E_FAIL = unchecked((int)0x80004005);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetGeometry(IntPtr self, IntPtr* geometry)
    {
        if (geometry == null) return E_POINTER;
        try
        {
            IntPtr held = ComWrappers.ComInterfaceDispatch.GetInstance<Source>((ComWrappers.ComInterfaceDispatch*)self).Geometry;
            Marshal.AddRef(held);
            *geometry = held;
            return S_OK;
        }
        catch
        {
            return E_FAIL;
        }
    }

    /// Composition then asks for the geometry as it is (GetGeometry).
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int TryGetGeometryUsingFactory(IntPtr self, IntPtr factory, IntPtr* geometry)
    {
        if (geometry != null) *geometry = IntPtr.Zero;
        return E_NOTIMPL;
    }
}
