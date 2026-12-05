using System;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// WPF's surface of a window made anew, for a window that was see-through (이슬's glass: a transparent composition
/// background) and is opaque again. WPF's render thread gives a window's render target an alpha channel the first time
/// its background goes below opaque and keeps it for the rest of the window's life; on a surface with alpha its words
/// are drawn in grey and its layers blended otherwise, so the window never again looks like one opened opaque. Renew
/// takes the window's target off WPF's list of windows it draws and puts it back, as WPF does for every window when a
/// remote session reconnects: its render target is built again from the opaque background, without the alpha channel,
/// and the next frame draws the whole window onto it. WPF has no public call for this (MediaContext's register and
/// unregister are internal); where they are not found, Renew returns false and the caller keeps its fallback.
internal static class FreshSurface
{
    private static readonly MethodInfo? unregister, register;
    private static bool logged;

    static FreshSurface()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var context = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
        unregister = context?.GetMethod("UnregisterICompositionTarget", flags);
        register = context?.GetMethod("RegisterICompositionTarget", flags);
    }

    /// `w`'s surface made anew from its background now; false when it could not be (the window not shown yet, its
    /// background not opaque, or WPF without the calls this needs).
    public static bool Renew(Window w)
    {
        if (PresentationSource.FromVisual(w) is not HwndSource { CompositionTarget: { } target } || target.BackgroundColor.A != 255) return false;
        if (!Fits(unregister, target) || !Fits(register, target))
        {
            Once("fresh surface: WPF's MediaContext register calls not found");
            return false;
        }
        object[] args = [w.Dispatcher, target];
        try
        {
            unregister!.Invoke(null, args);
            register!.Invoke(null, args);
        }
        catch (TargetInvocationException e)
        {
            Log.Error("fresh surface", e.InnerException ?? e);
            return false;
        }
        w.InvalidateVisual(); // a frame now: the new target has nothing on it until the window is drawn again
        return true;
    }

    // the call takes (Dispatcher, the target's composition interface): checked before the first of the pair runs, so a
    // window is never left off the list
    private static bool Fits(MethodInfo? m, HwndTarget target) =>
        m?.GetParameters() is [{ } d, { } t] && d.ParameterType == typeof(System.Windows.Threading.Dispatcher) && t.ParameterType.IsInstanceOfType(target);

    private static void Once(string what)
    {
        if (logged) return;
        logged = true;
        Log.Write(what);
    }
}
