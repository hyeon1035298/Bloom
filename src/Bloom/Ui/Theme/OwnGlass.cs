using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// The glass Bloom draws itself: the host backdrop (the screen behind, blurred by Windows) in the frost's colours
/// (GlassEffect), cut to a window's sheet with its tint, rim and shadows (GlassSheet), in Windows.UI.Composition visuals
/// called through their vtables as Native.WinRt does (no projection). A window's composition visuals always lie over its
/// own drawing, so the glass is drawn in a window of its own just under the glass window: a popup larger than it by the
/// sheet's shadows, shown, hidden, moved and cloaked with it, kept out of screen captures with it and gone with it to
/// another virtual desktop, never active and letting every click through. One compositor on the UI thread serves every
/// window. When composition fails, the glass ends for every window and they draw their sheets themselves in the theme's
/// solid colour (Failed).
internal static unsafe class OwnGlass
{
    private sealed class Layer(IntPtr glass, IntPtr under, IntPtr target, GlassSheet chrome)
    {
        public readonly IntPtr Glass = glass, Under = under;
        public readonly IntPtr Target = target; // ICompositionTarget
        public readonly GlassSheet Chrome = chrome; // the sheet (the target's root is the chrome's)
        public IntPtr Brush; // ICompositionEffectBrush, or a solid colour's brush
        public (bool Dark, GlassFrost Frost) PaintedFor;
        public bool On, Topmost;
        public Thickness Insets; // physical pixels between the two windows, including the clipped shadow
        public (float Scale, Thickness Reach) Shadow; // full reach across all looks, before clipping to this monitor
        public uint Affinity; // the glass window's display affinity, as last given to the glass
        public HwndSourceHook? Hook;
        public Func<int, int, bool, SheetShape>? Shape; // the sheet at the window's size (maximized: square, no shadow)
        public System.Windows.Media.Color? Solid; // the sheet in this colour instead of the glass (transparency effects off, or the window has a ground of its own)
    }

    private static IntPtr compositor; // ICompositor
    private static IntPtr queue; // the UI thread's DispatcherQueueController, which the compositor needs; kept for good
    private static int thread;
    private static bool broken; // the glass failed: every window draws its sheet itself from then on
    private static readonly Dictionary<IntPtr, Layer> layers = [];
    private static readonly Dictionary<bool, (GlassFrost Frost, IntPtr Factory)> factories = []; // the frost's ICompositionEffectFactory, by theme (dark or light)
    private static WinEventProc? onCloak; // held: Windows calls it for as long as Bloom runs

    /// The glass under `hwnd`: the sheet `shape` gives at the window's size with its rim and shadow (GlassSheet), in a
    /// window reaching past the glass window by the shadows that lets clicks through. `solid`: the sheet in this colour, with
    /// no glass. False when the glass can't be made: the caller draws the sheet itself.
    public static bool Show(Window w, IntPtr hwnd, bool dark, Func<int, int, bool, SheetShape> shape, System.Windows.Media.Color? solid)
    {
        if (broken) return false;
        try
        {
            if (!layers.TryGetValue(hwnd, out var layer))
            {
                IntPtr c = Compositor();
                if (c == IntPtr.Zero || HwndSource.FromHwnd(hwnd) is not { } source) return false;
                layer = Make(c, hwnd);
                Attach(w, hwnd, layer, source);
                layer.Chrome.SetActive(Win32.GetForegroundWindow() == hwnd);
            }
            layer.Shape = shape;
            layer.Solid = solid;
            Paint(layer, dark);
            if (!layer.On) SeeThrough(hwnd, true);
            layer.On = true;
            Follow(layer);
            return !broken;
        }
        catch (Exception e)
        {
            Failed(e);
            return false;
        }
    }

    /// The glass failed (a composition call refused): logged once, every glass taken away, and the windows repainted
    /// after this message, when they find it broken and draw their sheets themselves. Never thrown on into a window
    /// message.
    private static void Failed(Exception e)
    {
        Log.Error("own glass", e);
        if (broken) return;
        broken = true;
        foreach (var h in layers.Keys.ToList())
        {
            Remove(h);
            SeeThrough(h, false);
        }
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => Theme.Apply(Settings.Current.Theme));
    }

    /// A new layer kept for `hwnd`: it follows the window (and whether it is in use) and goes with it.
    private static void Attach(Window w, IntPtr hwnd, Layer layer, HwndSource source)
    {
        layers[hwnd] = layer;
        WatchCloaks();
        layer.Hook = (IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg == WM_WINDOWPOSCHANGED) Follow(layer);
            else if (msg == WM_ACTIVATE) Guard(() => layer.Chrome.SetActive((wp.ToInt64() & 0xFFFF) != 0));
            return IntPtr.Zero;
        };
        source.AddHook(layer.Hook);
        w.Closed += (_, _) => Remove(hwnd);
    }

    /// The chrome asked for something inside a window message: a failure ends the glass, never the message. Once the
    /// glass has failed nothing more is asked: every chrome is released (Failed), those a caller still holds too.
    private static void Guard(Action work)
    {
        if (broken) return;
        try
        {
            work();
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// A captioned window with no system backdrop fills its extended frame with DWM's frame colour where its drawing is
    /// clear; blur-behind with an empty region (no blur is drawn since Windows 8) makes the clear pixels show what is
    /// under the window instead: the glass.
    internal static void SeeThrough(IntPtr hwnd, bool on)
    {
        IntPtr none = on ? CreateRectRgn(0, 0, -1, -1) : IntPtr.Zero;
        var bb = new DWM_BLURBEHIND { dwFlags = 1 | 2 /* DWM_BB_ENABLE | DWM_BB_BLURREGION */, fEnable = on, hRgnBlur = none };
        _ = DwmEnableBlurBehindWindow(hwnd, ref bb);
        if (none != IntPtr.Zero) Win32.DeleteObject(none);
    }

    public static Thickness? Insets(IntPtr hwnd) =>
        layers.TryGetValue(hwnd, out var layer) && layer.On ? layer.Insets : null;

    /// The glass window cloaked or uncloaked (Glass.Cloak): the glass goes with it. Uncloaking, the glass is there
    /// before the window; cloaking, it goes after.
    public static void Cloak(IntPtr hwnd, bool on)
    {
        if (!layers.TryGetValue(hwnd, out var layer)) return;
        int v = on ? 1 : 0;
        _ = Win32.DwmSetWindowAttribute(layer.Under, Win32.DWMWA_CLOAK, ref v, 4);
    }

    /// The glass transparency changed (설정 > 테마 > 창 투명도, Theme.FollowGlass).
    public static void Follow()
    {
        foreach (var layer in layers.Values.Where(l => l.On).ToList()) Guard(() => Paint(layer, layer.PaintedFor.Dark));
    }

    /// Windows cloaks a window it moves to another virtual desktop (and every window of a desktop the user leaves) and
    /// tells nobody but the cloak's listeners: the glass, a window of its own that would stay behind, hides with its
    /// window and comes back with it, on the desktop that is then shown. One listener for Bloom's windows, on this thread.
    private static void WatchCloaks()
    {
        if (onCloak is not null) return;
        onCloak = (_, _, hwnd, obj, _, _, _) =>
        {
            if (obj == 0 /* the window itself */ && layers.TryGetValue(hwnd, out var layer)) Follow(layer);
        };
        _ = SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, IntPtr.Zero, onCloak, (uint)Environment.ProcessId, 0, 0 /* out of context: called on this thread */);
    }

    /// Cloaked by Windows (another virtual desktop), not by Glass.Cloak, under which the glass stays as it is.
    private static bool AwayOnAnotherDesktop(IntPtr hwnd) =>
        Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && (cloaked & 2 /* DWM_CLOAKED_SHELL */) != 0;

    /// The glass window moved, was resized, shown, hidden, restacked or cloaked by Windows: the glass goes just under it
    /// round its sheet, or hides with it.
    private static void Follow(Layer layer)
    {
        bool shown = layer.On && Win32.IsWindowVisible(layer.Glass) && !IsIconic(layer.Glass) && !AwayOnAnotherDesktop(layer.Glass);
        if (!shown || !Win32.GetWindowRect(layer.Glass, out var r))
        {
            Win32.SetWindowPos(layer.Under, IntPtr.Zero, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | SWP_HIDEWINDOW);
            return;
        }
        bool topmost = (Win32.GetWindowLongPtr(layer.Glass, Win32.GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0;
        if (topmost != layer.Topmost)
        {
            Win32.SetWindowPos(layer.Under, topmost ? Win32.HWND_TOPMOST : Win32.HWND_NOTOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            layer.Topmost = topmost;
        }
        // a window kept out of screen captures (the translation window, over the text it reads) has its glass kept out too
        if (GetWindowDisplayAffinity(layer.Glass, out uint affinity) && affinity != layer.Affinity && Win32.SetWindowDisplayAffinity(layer.Under, affinity))
            layer.Affinity = affinity;
        // maximized, the window reaches past its monitor by its resize border
        bool zoomed = IsZoomed(layer.Glass);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (zoomed && Win32.GetMonitorInfo(Win32.MonitorFromWindow(layer.Glass, 2 /* nearest */), ref info))
        {
            var w = info.rcWork;
            r = new Win32.RECT { Left = Math.Max(r.Left, w.Left), Top = Math.Max(r.Top, w.Top), Right = Math.Min(r.Right, w.Right), Bottom = Math.Min(r.Bottom, w.Bottom) };
        }
        if (layer.Shape is { } shape && !Lay(layer, shape, zoomed, ref r)) return;
        PlaceUnder(layer, r);
    }

    private static void PlaceUnder(Layer layer, Win32.RECT r)
    {
        // A drag normally only translates the glass. Check the actual stack: another window can have
        // come between the two even when the move itself leaves the z-order alone.
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        uint flags = Win32.SWP_NOACTIVATE | SWP_NOOWNERZORDER;
        if (!Win32.IsWindowVisible(layer.Under)) flags |= Win32.SWP_SHOWWINDOW;
        else if (Win32.GetWindow(layer.Glass, 2 /* GW_HWNDNEXT */) == layer.Under)
        {
            flags |= Win32.SWP_NOZORDER;
            if (Win32.GetWindowRect(layer.Under, out var current) && current.Right - current.Left == width && current.Bottom - current.Top == height)
            {
                if (current.Left == r.Left && current.Top == r.Top) return;
                flags |= Win32.SWP_NOSIZE;
            }
        }
        Win32.SetWindowPos(layer.Under, layer.Glass, r.Left, r.Top, width, height, flags);
    }

    /// The sheet laid out where the window `r` is, and `r` grown to the glass's window round it, by the shadows'
    /// reach held inside the monitor's work area (ShadowReach; none maximized). False when the chrome failed (Failed has
    /// taken the layer away).
    private static bool Lay(Layer layer, Func<int, int, bool, SheetShape> shape, bool zoomed, ref Win32.RECT r)
    {
        try
        {
            var sheet = shape(r.Right - r.Left, r.Bottom - r.Top, zoomed);
            var around = r;
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!zoomed && Win32.GetMonitorInfo(Win32.MonitorFromWindow(layer.Glass, 2 /* nearest */), ref info))
            {
                if (layer.Shadow.Scale != sheet.Scale) layer.Shadow = (sheet.Scale, ShadowReach.Of(sheet.Scale));
                around = ShadowReach.Around(r, layer.Shadow.Reach, info.rcWork);
            }
            layer.Chrome.Layout(sheet, new Vector2(r.Left - around.Left, r.Top - around.Top));
            layer.Insets = new Thickness(r.Left - around.Left, r.Top - around.Top, around.Right - r.Right, around.Bottom - r.Bottom);
            r = around;
            return true;
        }
        catch (Exception e)
        {
            Failed(e);
            return false;
        }
    }

    /// The glass's window for `glass`: it reaches past the glass window by the shadows, so it is layered and transparent
    /// to the mouse (a click on the shadow goes to the window behind), and holds the chrome.
    private static Layer Make(IntPtr c, IntPtr glass)
    {
        uint ex = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT;
        IntPtr under = CreateWindowEx(ex, UnderClass(), null, WS_POPUP | WS_DISABLED,
            0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        if (under == IntPtr.Zero) throw new InteropFailure("glass window", Marshal.GetHRForLastWin32Error());
        try
        {
            if (!SetLayeredWindowAttributes(under, 0, 255, LWA_ALPHA)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError(), "glass window");
            int on = 1, corner = DWMWCP_DONOTROUND, none = Win32.DWMWA_COLOR_NONE;
            _ = Win32.DwmSetWindowAttribute(under, Win32.DWMWA_TRANSITIONS_FORCEDISABLED, ref on, 4);
            _ = Win32.DwmSetWindowAttribute(under, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
            _ = Win32.DwmSetWindowAttribute(under, Win32.DWMWA_BORDER_COLOR, ref none, 4);
            // the host backdrop draws what is behind the window only once the window allows it
            _ = Win32.DwmSetWindowAttribute(under, Win32.DWMWA_USE_HOSTBACKDROPBRUSH, ref on, 4);
            IntPtr target = IntPtr.Zero;
            GlassSheet? chrome = null;
            try
            {
                target = Query(Target(c, under), IID_ICompositionTarget);
                chrome = new GlassSheet(c);
                SetRoot(target, chrome.Root);
                return new Layer(glass, under, target, chrome);
            }
            catch
            {
                chrome?.Dispose();
                Close(ref target);
                throw;
            }
        }
        catch
        {
            DestroyWindow(under);
            throw;
        }
    }

    /// The sheet in the glass (or in its solid colour) and the theme's look.
    private static void Paint(Layer layer, bool dark)
    {
        var look = GlassLook.Window(dark);
        var frost = layer.Solid is null ? look.Frost : default; // the solid colour has none, and is no frost's
        IntPtr brush = layer.Solid is { } solid ? CompositionCalls.SolidBrush(compositor, solid) : layer.PaintedFor == (dark, frost) ? IntPtr.Zero : OverBackdrop(Factory(dark, frost));
        if (brush == IntPtr.Zero)
        {
            layer.Chrome.Paint(layer.Brush, look);
            return;
        }
        try
        {
            layer.Chrome.Paint(brush, look);
        }
        catch
        {
            Close(ref brush);
            throw;
        }
        Close(ref layer.Brush);
        layer.Brush = brush;
        layer.PaintedFor = (dark, frost);
    }

    /// An effect made by `factory` over the host backdrop (an ICompositionEffectBrush, the caller's).
    private static IntPtr OverBackdrop(IntPtr factory)
    {
        IntPtr brush = WinRt.Call(factory, WinRt.First); // ICompositionEffectFactory.CreateBrush
        try
        {
            IntPtr c3 = Query(compositor, IID_ICompositor3, release: false), backdrop = IntPtr.Zero;
            try
            {
                backdrop = Query(WinRt.Call(c3, WinRt.First), IID_ICompositionBrush); // ICompositor3.CreateHostBackdropBrush
                IntPtr name = WinRt.HString(GlassEffect.Backdrop);
                try
                {
                    WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)WinRt.Slot(brush, 7))(brush, name, backdrop)); // SetSourceParameter
                }
                finally
                {
                    WinRt.FreeHString(name);
                }
            }
            finally
            {
                Marshal.Release(c3);
                if (backdrop != IntPtr.Zero) Marshal.Release(backdrop);
            }
            return brush;
        }
        catch
        {
            Close(ref brush);
            throw;
        }
    }

    /// The factory of a theme's frost, one for every window.
    private static IntPtr Factory(bool dark, GlassFrost frost)
    {
        if (factories.TryGetValue(dark, out var made) && made.Frost == frost) return made.Factory;
        IntPtr effect = GlassEffect.Make(frost), factory;
        try
        {
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)WinRt.Slot(compositor, 11))(compositor, effect, &factory)); // CreateEffectFactory
        }
        finally
        {
            Marshal.Release(effect);
        }
        try
        {
            int status = WinRt.GetInt(factory, WinRt.First + 2); // LoadStatus: 0 Success, 2 Pending
            if (status is not (0 or 2))
            {
                int why = WinRt.GetInt(factory, WinRt.First + 1); // ExtendedError
                throw new InteropFailure("frost " + status, why < 0 ? why : unchecked((int)0x80004005));
            }
        }
        catch
        {
            Close(ref factory);
            throw;
        }
        IntPtr old = made.Factory;
        Close(ref old);
        factories[dark] = (frost, factory);
        return factory;
    }

    private static void Remove(IntPtr hwnd)
    {
        if (!layers.Remove(hwnd, out var layer)) return;
        try
        {
            if (layer.Hook is not null) HwndSource.FromHwnd(hwnd)?.RemoveHook(layer.Hook);
            SetRoot(layer.Target, IntPtr.Zero);
        }
        catch (Exception e)
        {
            Log.Error("own glass", e); // what the layer holds is let go all the same
        }
        IntPtr target = layer.Target; // the root is the chrome's
        layer.Chrome.Dispose();
        Close(ref layer.Brush);
        Close(ref target);
        DestroyWindow(layer.Under);
    }

    /// The UI thread's compositor, made on the first glass window; null on another thread.
    private static IntPtr Compositor()
    {
        if (compositor != IntPtr.Zero) return thread == Environment.CurrentManagedThreadId ? compositor : IntPtr.Zero;
        var options = new DispatcherQueueOptions { Size = sizeof(DispatcherQueueOptions), ThreadType = 2 /* current */, Apartment = 2 /* STA */ };
        int hr = CreateDispatcherQueueController(options, out queue);
        if (hr < 0) Log.Write($"own glass: dispatcher queue 0x{hr:X8}"); // a queue already on the thread serves as well
        IntPtr factory = WinRt.Factory("Windows.UI.Composition.Compositor", IID_IActivationFactory);
        try
        {
            compositor = Query(WinRt.Call(factory, WinRt.First), IID_ICompositor); // IActivationFactory.ActivateInstance
        }
        finally
        {
            Marshal.Release(factory);
        }
        thread = Environment.CurrentManagedThreadId;
        return compositor;
    }

    private static readonly Guid IID_IActivationFactory = new("00000035-0000-0000-C000-000000000046");
    private static readonly Guid IID_IClosable = new("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");
    private static readonly Guid IID_ICompositor = new("B403CA50-7F8C-4E83-985F-CC45060036D8");
    private static readonly Guid IID_ICompositor3 = new("C9DD8EF0-6EB1-4E3C-A658-675D9C64D4AB");
    private static readonly Guid IID_ICompositionBrush = new("AB0D7608-30C0-40E9-B568-B60A6BD1FB46");
    private static readonly Guid IID_ICompositionTarget = new("A1BEA8BA-D726-4663-8129-6B5E7927FFA6");
    private static readonly Guid IID_IVisual = new("117E202D-A859-4C89-873B-C2AA566788E3");

    /// `p` as `iid`; `p` is released unless `release` is false.
    private static IntPtr Query(IntPtr p, Guid iid, bool release = true)
    {
        try
        {
            WinRt.Check(Marshal.QueryInterface(p, in iid, out IntPtr q));
            return q;
        }
        finally
        {
            if (release) Marshal.Release(p);
        }
    }

    /// ICompositionTarget.put_Root (`visual` a visual, or none).
    private static void SetRoot(IntPtr target, IntPtr visual)
    {
        IntPtr v = visual == IntPtr.Zero ? IntPtr.Zero : Query(visual, IID_IVisual, release: false);
        try
        {
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)WinRt.Slot(target, 7))(target, v));
        }
        finally
        {
            if (v != IntPtr.Zero) Marshal.Release(v);
        }
    }

    /// A composition object closed (IClosable.Close: its resources go now, not with the last reference) and released.
    internal static void Close(ref IntPtr p)
    {
        if (p == IntPtr.Zero) return;
        if (Marshal.QueryInterface(p, in IID_IClosable, out IntPtr closable) >= 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<IntPtr, int>)WinRt.Slot(closable, WinRt.First))(closable);
            Marshal.Release(closable);
        }
        Marshal.Release(p);
        p = IntPtr.Zero;
    }

    private static readonly Guid IID_ICompositorDesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");

    /// ICompositorDesktopInterop.CreateDesktopWindowTarget (an IDesktopWindowTarget).
    private static IntPtr Target(IntPtr c, IntPtr hwnd)
    {
        IntPtr interop = Query(c, IID_ICompositorDesktopInterop, release: false);
        try
        {
            IntPtr target;
            WinRt.Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)WinRt.Slot(interop, 3))(interop, hwnd, 0, &target));
            return target;
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    // ── the glass's own window ──────────────────────────────────────────────────────────────────

    private const string ClassName = "Bloom.GlassUnder";
    private static bool registered;

    /// A window class with no procedure of our own and no background: the window holds only the composition visuals.
    private static string UnderClass()
    {
        if (registered) return ClassName;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = NativeLibrary.GetExport(GetModuleHandle("user32.dll"), "DefWindowProcW"),
            hInstance = GetModuleHandle(null),
            lpszClassName = ClassName,
        };
        if (RegisterClassEx(ref wc) == 0) throw new InteropFailure("glass window class", Marshal.GetHRForLastWin32Error());
        registered = true;
        return ClassName;
    }

    private const int WM_WINDOWPOSCHANGED = 0x0047, WM_ACTIVATE = 0x0006;
    private const uint EVENT_OBJECT_CLOAKED = 0x8017, EVENT_OBJECT_UNCLOAKED = 0x8018;
    private const int DWMWCP_DONOTROUND = 1;
    private const uint WS_POPUP = 0x80000000, WS_DISABLED = 0x08000000;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    private const uint WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, LWA_ALPHA = 0x2;
    private const uint SWP_HIDEWINDOW = 0x0080, SWP_NOOWNERZORDER = 0x0200;

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int Size, ThreadType, Apartment;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_BLURBEHIND
    {
        public int dwFlags;
        public bool fEnable;
        public IntPtr hRgnBlur;
        public bool fTransitionOnMaximized;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("CoreMessaging.dll")] private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);
    [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref DWM_BLURBEHIND bb);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
