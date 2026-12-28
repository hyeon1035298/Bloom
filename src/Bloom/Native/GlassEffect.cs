using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// The frost of the glass (GlassFrost) as an effect on the host backdrop, which is what is behind the window, blurred by
/// Windows: its colours spread, then its light brought into the frost's range, so that a white window behind a dark Bloom
/// window comes out dark (and a black one behind a light window light) and the words keep reading on it. Two Direct2D
/// effects that composition runs itself: a ColorMatrix and over it a GammaTransfer.
/// Composition only asks an effect description its effect's CLSID, its properties by Direct2D's index and its sources
/// (IGraphicsEffectD2D1Interop), so the descriptions are small COM objects of our own instead of Win2D's.
internal static unsafe class GlassEffect
{
    private static readonly Guid IID_IGraphicsEffect = new("CB51C0CE-8FE6-4636-B202-861FAA07D8F3");
    private static readonly Guid IID_IGraphicsEffectSource = new("2D8F9DDC-4339-4EB9-9216-F9DEB75658A2");
    private static readonly Guid IID_IGraphicsEffectD2D1Interop = new("2FC57384-A068-44D7-A331-30982FCF7177");
    private static readonly Guid IID_IInspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    private static readonly Guid IID_IAgileObject = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");
    private static readonly Guid IID_IPropertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
    private static readonly Guid IID_IPropertyValueStatics = new("629BDBC8-D932-4FF4-96B9-8D96C5C1E858");
    private static readonly Guid IID_ICompositionEffectSourceParameterFactory = new("B3D9F276-ABA3-4724-ACF3-D0397464DB1C");

    // d2d1effects.h
    private static readonly Guid CLSID_ColorMatrix = new("921F03D6-641C-47DF-852D-B4BB6153AE11");
    private static readonly Guid CLSID_GammaTransfer = new("409444C4-C419-41A0-B0C1-8CD0C0A18E42");

    /// The source parameter the backdrop brush is set to (CompositionEffectBrush.SetSourceParameter).
    public const string Backdrop = "Backdrop";

    /// The effect description of `frost` (an IGraphicsEffect, owned by the caller).
    public static IntPtr Make(GlassFrost frost) => Ranged(Saturated(frost.Saturation), frost);

    /// The source parameter Backdrop with its colour spread by `s` through a ColorMatrix, as an effect's source.
    private static IntPtr Saturated(float s)
    {
        float* m = stackalloc float[20];
        Saturate(s, m);
        var properties = new List<IntPtr>(); // until the effect holds them
        IntPtr source = SourceParameter(Backdrop);
        try
        {
            // every property in Direct2D's order: composition refuses fewer
            properties.Add(SingleArray(m, 20)); // COLOR_MATRIX
            properties.Add(UInt32(1)); // ALPHA_MODE: D2D1_COLORMATRIX_ALPHA_MODE_PREMULTIPLIED
            properties.Add(Boolean(true)); // CLAMP_OUTPUT: the spread colour kept inside 0–1
            var saturate = new Effect(CLSID_ColorMatrix, [.. properties], [source]);
            properties.Clear();
            source = IntPtr.Zero;
            return Wrap(saturate, IID_IGraphicsEffectSource);
        }
        finally
        {
            foreach (var p in properties) Marshal.Release(p);
            if (source != IntPtr.Zero) Marshal.Release(source);
        }
    }

    /// `source` (taken over) with its light brought into `frost`'s range by a gamma transfer, as an IGraphicsEffect.
    private static IntPtr Ranged(IntPtr source, GlassFrost frost)
    {
        var properties = new List<IntPtr>();
        try
        {
            // amplitude, exponent, offset and whether it is off, for red, green, blue and alpha, then CLAMP_OUTPUT
            for (int channel = 0; channel < 4; channel++)
            {
                bool alpha = channel == 3;
                properties.Add(Single(alpha ? 1 : frost.White - frost.Black));
                properties.Add(Single(alpha ? 1 : frost.Bend));
                properties.Add(Single(alpha ? 0 : frost.Black));
                properties.Add(Boolean(alpha));
            }
            properties.Add(Boolean(true));
            var range = new Effect(CLSID_GammaTransfer, [.. properties], [source]);
            properties.Clear();
            source = IntPtr.Zero;
            return Wrap(range, IID_IGraphicsEffect);
        }
        finally
        {
            foreach (var p in properties) Marshal.Release(p);
            if (source != IntPtr.Zero) Marshal.Release(source);
        }
    }

    /// Direct2D's 5×4 colour matrix (a row per input R, G, B, A and the offset; a column per output) that saturates by
    /// `s` round each pixel's luminance (Rec. 709 weights), alpha kept: 1 leaves the colour, more spreads it.
    private static void Saturate(float s, float* m)
    {
        float r = 0.2126f * (1 - s), g = 0.7152f * (1 - s), b = 0.0722f * (1 - s);
        float[] rows = [r + s, r, r, 0, g, g + s, g, 0, b, b, b + s, 0, 0, 0, 0, 1, 0, 0, 0, 0];
        for (int i = 0; i < 20; i++) m[i] = rows[i];
    }

    // ── property values and the source parameter ────────────────────────────────────────────────

    private static IntPtr statics; // IPropertyValueStatics (agile)

    private static IntPtr Statics() => statics != IntPtr.Zero ? statics : statics = WinRt.Factory("Windows.Foundation.PropertyValue", IID_IPropertyValueStatics);

    /// PropertyValue.CreateUInt32, as its IPropertyValue.
    private static IntPtr UInt32(uint v)
    {
        IntPtr s = Statics(), made;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)WinRt.Slot(s, 11))(s, v, &made));
        return QueryAndRelease(made, IID_IPropertyValue);
    }

    /// PropertyValue.CreateBoolean, as its IPropertyValue.
    private static IntPtr Boolean(bool v)
    {
        IntPtr s = Statics(), made;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, byte, IntPtr*, int>)WinRt.Slot(s, 17))(s, v ? (byte)1 : (byte)0, &made));
        return QueryAndRelease(made, IID_IPropertyValue);
    }

    /// PropertyValue.CreateSingle, as its IPropertyValue.
    private static IntPtr Single(float v)
    {
        IntPtr s = Statics(), made;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, float, IntPtr*, int>)WinRt.Slot(s, 14))(s, v, &made));
        return QueryAndRelease(made, IID_IPropertyValue);
    }

    /// PropertyValue.CreateSingleArray, as its IPropertyValue.
    private static IntPtr SingleArray(float* v, uint length)
    {
        IntPtr s = Statics(), made;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, float*, IntPtr*, int>)WinRt.Slot(s, 33))(s, length, v, &made));
        return QueryAndRelease(made, IID_IPropertyValue);
    }

    private static IntPtr SourceParameter(string name)
    {
        IntPtr factory = WinRt.Factory("Windows.UI.Composition.CompositionEffectSourceParameter", IID_ICompositionEffectSourceParameterFactory);
        IntPtr h = WinRt.HString(name);
        try
        {
            IntPtr p;
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Slot(factory, WinRt.First))(factory, h, &p));
            return QueryAndRelease(p, IID_IGraphicsEffectSource);
        }
        finally
        {
            WinRt.FreeHString(h);
            Marshal.Release(factory);
        }
    }

    private static IntPtr QueryAndRelease(IntPtr p, Guid iid)
    {
        if (p == IntPtr.Zero) throw new InteropFailure("no object", unchecked((int)0x80004003));
        try
        {
            WinRt.Check(Marshal.QueryInterface(p, in iid, out IntPtr q));
            return q;
        }
        finally
        {
            Marshal.Release(p);
        }
    }

    // ── the effect descriptions ─────────────────────────────────────────────────────────────────

    /// One effect: its CLSID, its properties in Direct2D's order and its inputs, each pointer held until the description
    /// is gone.
    private sealed class Effect(Guid id, IntPtr[] properties, IntPtr[] sources)
    {
        public readonly Guid Id = id;
        public readonly IntPtr[] Properties = properties, Sources = sources;
        public IntPtr Name; // HSTRING

        ~Effect()
        {
            foreach (var p in Properties) Marshal.Release(p);
            foreach (var s in Sources) Marshal.Release(s);
            WinRt.FreeHString(Name);
        }
    }

    private static readonly Wrappers wrappers = new();

    private static IntPtr Wrap(Effect e, Guid iid) => QueryAndRelease(wrappers.GetOrCreateComInterfaceForObject(e, CreateComInterfaceFlags.None), iid);

    private static Effect This(IntPtr self) => ComWrappers.ComInterfaceDispatch.GetInstance<Effect>((ComWrappers.ComInterfaceDispatch*)self);

    private const int S_OK = 0, E_POINTER = unchecked((int)0x80004003), E_INVALIDARG = unchecked((int)0x80070057), E_FAIL = unchecked((int)0x80004005);

    /// IGraphicsEffect, IGraphicsEffectSource (and IInspectable), IGraphicsEffectD2D1Interop and IAgileObject (composition
    /// may read the description from its own thread; it holds only read-only values).
    private sealed class Wrappers : ComWrappers
    {
        private static readonly ComInterfaceEntry* entries = Entries();
        private const int Count = 5;

        private static ComInterfaceEntry* Entries()
        {
            GetIUnknownImpl(out IntPtr qi, out IntPtr addRef, out IntPtr release);
            IntPtr* Table(int slots)
            {
                var t = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Wrappers), sizeof(IntPtr) * slots);
                t[0] = qi;
                t[1] = addRef;
                t[2] = release;
                return t;
            }
            IntPtr* unknown = Table(3);
            IntPtr* inspectable = Table(6);
            OwnInspectable.Fill(inspectable);
            IntPtr* effect = Table(8);
            OwnInspectable.Fill(effect);
            effect[6] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&GetName;
            effect[7] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)&PutName;
            IntPtr* d2d = Table(9);
            d2d[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, int>)&GetEffectId;
            d2d[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, char*, uint*, int*, int>)&GetNamedPropertyMapping;
            d2d[5] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)&GetPropertyCount;
            d2d[6] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)&GetProperty;
            d2d[7] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)&GetSource;
            d2d[8] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)&GetSourceCount;
            var e = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(Wrappers), sizeof(ComInterfaceEntry) * Count);
            e[0] = new ComInterfaceEntry { IID = IID_IGraphicsEffect, Vtable = (IntPtr)effect };
            e[1] = new ComInterfaceEntry { IID = IID_IGraphicsEffectSource, Vtable = (IntPtr)inspectable };
            e[2] = new ComInterfaceEntry { IID = IID_IInspectable, Vtable = (IntPtr)inspectable };
            e[3] = new ComInterfaceEntry { IID = IID_IGraphicsEffectD2D1Interop, Vtable = (IntPtr)d2d };
            e[4] = new ComInterfaceEntry { IID = IID_IAgileObject, Vtable = (IntPtr)unknown };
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

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetName(IntPtr self, IntPtr* name)
    {
        if (name == null) return E_POINTER;
        try
        {
            return WindowsDuplicateString(This(self).Name, name);
        }
        catch
        {
            return E_FAIL;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int PutName(IntPtr self, IntPtr name)
    {
        try
        {
            var e = This(self);
            WinRt.FreeHString(e.Name);
            e.Name = IntPtr.Zero;
            IntPtr copy;
            int hr = WindowsDuplicateString(name, &copy);
            if (hr >= 0) e.Name = copy;
            return hr;
        }
        catch
        {
            return E_FAIL;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetEffectId(IntPtr self, Guid* id)
    {
        if (id == null) return E_POINTER;
        try
        {
            *id = This(self).Id;
            return S_OK;
        }
        catch
        {
            return E_FAIL;
        }
    }

    /// No property is named: nothing here is animated.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetNamedPropertyMapping(IntPtr self, char* name, uint* index, int* mapping) => E_INVALIDARG;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetPropertyCount(IntPtr self, uint* count) => Count(self, count, e => e.Properties);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetProperty(IntPtr self, uint index, IntPtr* value) => Item(self, index, value, e => e.Properties);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetSource(IntPtr self, uint index, IntPtr* source) => Item(self, index, source, e => e.Sources);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int GetSourceCount(IntPtr self, uint* count) => Count(self, count, e => e.Sources);

    private static int Count(IntPtr self, uint* count, Func<Effect, IntPtr[]> list)
    {
        if (count == null) return E_POINTER;
        try
        {
            *count = (uint)list(This(self)).Length;
            return S_OK;
        }
        catch
        {
            return E_FAIL;
        }
    }

    private static int Item(IntPtr self, uint index, IntPtr* item, Func<Effect, IntPtr[]> list)
    {
        if (item == null) return E_POINTER;
        try
        {
            var items = list(This(self));
            if (index >= items.Length) return E_INVALIDARG;
            Marshal.AddRef(items[index]);
            *item = items[index];
            return S_OK;
        }
        catch
        {
            return E_FAIL;
        }
    }

    [DllImport("combase.dll")] private static extern int WindowsDuplicateString(IntPtr original, IntPtr* copy);
}
