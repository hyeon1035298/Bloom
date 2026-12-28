using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// The Windows.UI.Composition calls the glass's pieces (GlassSheet) make, through their vtables as OwnGlass does (no
/// projection; slot numbers from this PC's Windows.UI.winmd). Every call checks its HRESULT and throws on a failure,
/// which OwnGlass catches: a failure ends the glass for every window (OwnGlass.Failed).
internal static unsafe class CompositionCalls
{
    public static IntPtr Q(IntPtr p, Guid iid)
    {
        WinRt.Check(Marshal.QueryInterface(p, in iid, out IntPtr q));
        return q;
    }

    public static void Put(IntPtr obj, int slot, IntPtr arg) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)WinRt.Slot(obj, slot))(obj, arg));

    /// `obj`'s method at `slot` taking `arg` and handing back an object (the caller's).
    public static IntPtr Out(IntPtr obj, int slot, IntPtr arg)
    {
        IntPtr result;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Slot(obj, slot))(obj, arg, &result));
        return result;
    }

    public static void Float(IntPtr obj, int slot, float v) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, float, int>)WinRt.Slot(obj, slot))(obj, v));

    public static void Vec2(IntPtr obj, int slot, Vector2 v) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, Vector2, int>)WinRt.Slot(obj, slot))(obj, v));

    public static void Vec3(IntPtr obj, int slot, Vector3 v) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, Vector3, int>)WinRt.Slot(obj, slot))(obj, v));

    /// put_Color of a colour brush or a gradient stop (both at slot 7).
    public static void SetColor(IntPtr brushOrStop, Color color) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, WinColor, int>)WinRt.Slot(brushOrStop, 7))(brushOrStop, new WinColor(color)));

    /// A solid colour brush (an ICompositionColorBrush, the caller's): ICompositor.CreateColorBrush(color).
    public static IntPtr SolidBrush(IntPtr compositor, Color color)
    {
        IntPtr b;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, WinColor, IntPtr*, int>)WinRt.Slot(compositor, 8))(compositor, new WinColor(color), &b));
        return b;
    }

    /// ICompositor4.CreateColorGradientStop(offset, color) (the caller's).
    public static IntPtr GradientStop(IntPtr compositor4, float offset, Color color)
    {
        IntPtr stop;
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, float, WinColor, IntPtr*, int>)WinRt.Slot(compositor4, 7))(compositor4, offset, new WinColor(color), &stop));
        return stop;
    }

    /// IDropShadow.put_Color.
    public static void ShadowColor(IntPtr shadow, Color color) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, WinColor, int>)WinRt.Slot(shadow, 9))(shadow, new WinColor(color)));

    /// `geometry` (an ICompositionRoundedRectangleGeometry) at `offset`, `size` and `radius`.
    public static void SetRoundedRect(IntPtr geometry, Vector2 offset, Vector2 size, float radius)
    {
        Vec2(geometry, 9, offset); // put_Offset
        Vec2(geometry, 11, Vector2.Max(size, Vector2.Zero)); // put_Size
        Vec2(geometry, 7, new Vector2(MathF.Max(0, radius))); // put_CornerRadius
    }

    /// A visual sized as its parent (IVisual2.put_RelativeSizeAdjustment = 1, 1).
    public static void FillParent(IntPtr visual) => With(visual, IID_IVisual2, v2 => Vec2(v2, 11, Vector2.One));

    public static void SetVisual(IntPtr visual, Vector2 offset, Vector2 size) => With(visual, IID_IVisual, (Offset: offset, Size: size), static (v, to) =>
    {
        Vec3(v, 21, new Vector3(to.Offset, 0)); // put_Offset
        Vec2(v, 36, Vector2.Max(to.Size, Vector2.Zero)); // put_Size
    });

    /// A setter that takes a 32-bit enum.
    public static void SetInt(IntPtr obj, int slot, int v) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, int, int>)WinRt.Slot(obj, slot))(obj, v));

    /// IVisual.put_IsVisible.
    public static void Visible(IntPtr visual, bool on) => With(visual, IID_IVisual, on ? (byte)1 : (byte)0, static (v, shown) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)WinRt.Slot(v, 19))(v, shown)));

    /// IVisual.put_Opacity.
    public static void Opacity(IntPtr visual, float share) => With(visual, IID_IVisual, share, static (v, opacity) => Float(v, 23, opacity));

    /// `visual` cut to `clip` (a composition clip; zero: whole).
    public static void ClipTo(IntPtr visual, IntPtr clip)
    {
        IntPtr asClip = clip == IntPtr.Zero ? IntPtr.Zero : Q(clip, IID_ICompositionClip);
        try
        {
            With(visual, IID_IVisual, asClip, static (v, cut) => Put(v, 15, cut)); // IVisual.put_Clip
        }
        finally
        {
            if (asClip != IntPtr.Zero) Marshal.Release(asClip);
        }
    }

    /// `p` as `iid` for the time of `use`, released after it.
    public static void With(IntPtr p, Guid iid, Action<IntPtr> use)
    {
        IntPtr q = Q(p, iid);
        try
        {
            use(q);
        }
        finally
        {
            Marshal.Release(q);
        }
    }

    /// The same with what `use` needs handed to it: a static `use` then makes no object, for the calls that come with
    /// every step of a window's move.
    public static void With<T>(IntPtr p, Guid iid, T arg, Action<IntPtr, T> use)
    {
        IntPtr q = Q(p, iid);
        try
        {
            use(q, arg);
        }
        finally
        {
            Marshal.Release(q);
        }
    }

    /// Windows.UI.Color as WinRT lays it out.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct WinColor(Color c)
    {
        public readonly byte A = c.A, R = c.R, G = c.G, B = c.B;
    }

    public static readonly Guid IID_ICompositor2 = new("735081DC-5E24-45DA-A38F-E32CC349A9A0");
    public static readonly Guid IID_ICompositor4 = new("AE47E78A-7910-4425-A482-A05B758ADCE9");
    public static readonly Guid IID_ICompositor5 = new("48EA31AD-7FCD-4076-A79C-90CC4B852C9B");
    public static readonly Guid IID_ICompositor6 = new("7A38B2BD-CEC8-4EEB-830F-D8D07AEDEBC3");
    public static readonly Guid IID_IVisual = new("117E202D-A859-4C89-873B-C2AA566788E3");
    public static readonly Guid IID_IVisual2 = new("3052B611-56C3-4C3E-8BF3-F6E1AD473F06");
    public static readonly Guid IID_IContainerVisual = new("02F6BC74-ED20-4773-AFE6-D49B4A93DB32");
    public static readonly Guid IID_ISpriteVisual2 = new("588C9664-997A-4850-91FE-53CB58F81CE9");
    public static readonly Guid IID_ICompositorWithVisualSurface = new("CFA1658B-0123-4551-8891-89BDCC40322B");
    public static readonly Guid IID_ICompositionSurface = new("1527540D-42C7-47A6-A408-668F79A90DFB");
    public static readonly Guid IID_ICompositionShadow = new("329E52E2-4335-49CC-B14A-37782D10F0C4");
    public static readonly Guid IID_ICompositionGeometry = new("E985217C-6A17-4207-ABD8-5FD3DD612A9D");
    public static readonly Guid IID_ICompositionClip = new("1CCD2A52-CFC7-4ACE-9983-146BB8EB6A3C");
    public static readonly Guid IID_ICompositionShape = new("B47CE2F7-9A88-42C4-9E87-2E500CA8688C");
    public static readonly Guid IID_ICompositionBrush = new("AB0D7608-30C0-40E9-B568-B60A6BD1FB46");
    public static readonly Guid IID_ICompositionGradientBrush = new("1D9709E0-FFC6-4C0E-A9AB-34144D4C9098");

    /// IVector<CompositionColorGradientStop>: the stop collection's default interface is an empty one, so its vector is
    /// asked for by the parameterized interface's id (Windows' pinterface rule for IVector`1 of that runtime class).
    public static readonly Guid IID_IVectorOfColorGradientStop = new("BF2E107E-F3DB-56CD-91ED-C1129406D552");
}
