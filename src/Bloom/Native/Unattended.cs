using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Bloom.Core;

namespace Bloom.Native;

/// A run with no one in front of it (QA pictures, benches and measurements: Options.Unattended) never activates a window
/// of Bloom's and never takes or hands on the foreground, even when Windows would allow it: after ForegroundLockTimeout
/// without input (about 200 s) any process may take it, and an off-screen capture once did. This is the one place that
/// knows. Win32's foreground calls and Bloom's Front helpers ask Holds; every Window type shows without activation;
/// a keyboard focus that would make Windows activate a window is refused; a CBT hook on the UI thread refuses whatever
/// still tries. Each refusal is counted and logged. An ordinary run never turns it on and nothing here changes it.
internal static class Unattended
{
    public static bool On { get; private set; }

    private static int held;

    /// Activation requests refused in this run.
    public static int Held => Volatile.Read(ref held);

    /// The first refusals are logged one by one (what asked), the rest only in the count at the end.
    private const int LoggedMost = 40;

    /// True (the caller does nothing) in an unattended run, counted and logged; false in an ordinary one.
    public static bool Holds(string what)
    {
        if (!On) return false;
        if (Interlocked.Increment(ref held) <= LoggedMost) Log.Write("unattended: held " + what);
        return true;
    }

    /// Window.Activate for Bloom's windows: refused in an unattended run.
    public static bool Activate(Window w) => !Holds("Activate " + w.GetType().Name) && w.Activate();

    /// ShowWindow's command in an unattended run: the one that shows the same without activating, or -1 for one that
    /// can't (a maximize activates in every form). Others pass as they are.
    public static int ShowCommand(int cmd) => cmd switch
    {
        SW_SHOWNORMAL or SW_RESTORE or SW_SHOWDEFAULT => SW_SHOWNOACTIVATE,
        SW_SHOW => SW_SHOWNA,
        SW_SHOWMINIMIZED or SW_MINIMIZE => SW_SHOWMINNOACTIVE, // a plain minimize activates the next window: maybe the user's
        SW_SHOWMAXIMIZED => -1,
        _ => cmd,
    };

    /// SetWindowPos's flags in an unattended run: never one that activates.
    public static uint PosFlags(uint flags) => (flags & Win32.SWP_NOACTIVATE) != 0 || !Holds("SetWindowPos") ? flags : flags | Win32.SWP_NOACTIVATE;

    private const int SW_SHOWNORMAL = 1, SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4, SW_SHOW = 5, SW_MINIMIZE = 6,
        SW_SHOWMINNOACTIVE = 7, SW_SHOWNA = 8, SW_RESTORE = 9, SW_SHOWDEFAULT = 10;

    /// Turns it on for this process, on the UI thread before any window is made (Program, from the options).
    public static void Begin()
    {
        if (On) return;
        On = true;
        // its cost is logged: --qa-measure and --qa-summon runs carry it and an ordinary run doesn't (CPU / RAM tables)
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        long bytes = me.PrivateMemorySize64;
        ShowInactive();
        // WPF's Focus() on an element of a window that isn't active asks Windows for the focus, which activates the window
        EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(NoFocus));
        hook = Win32.SetWindowsHookEx(WH_CBT, cbt, IntPtr.Zero, Win32.GetCurrentThreadId());
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log.Write($"unattended: {Held} activation requests held");
        me.Refresh();
        Log.Write($"unattended: on in {clock.ElapsedMilliseconds} ms, private bytes +{(me.PrivateMemorySize64 - bytes) / 1024} KB"
            + (hook == IntPtr.Zero ? ", no CBT hook" : ""));
    }

    /// Every Window type of Bloom's shows without activation (ShowActivated false by default, and false whatever it is set
    /// to). A plain Window can't be given another default: those made in an unattended run say ShowActivated = false.
    private static void ShowInactive()
    {
        foreach (var t in typeof(Unattended).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Window)) && !t.ContainsGenericParameters))
        {
            try
            {
                Window.ShowActivatedProperty.OverrideMetadata(t, new FrameworkPropertyMetadata(false, null, (_, value) => On ? false : value));
            }
            catch (ArgumentException e)
            {
                Log.Error("unattended: " + t.Name, e);
            }
        }
    }

    private static void NoFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!On || e.Handled || e.NewFocus is not DependencyObject to) return;
        // within the window Windows already gave the focus to (none, as nothing is activated) WPF asks Windows nothing
        if (PresentationSource.FromDependencyObject(to) is HwndSource s && GetFocus() == s.Handle) return;
        e.Handled = true;
        Holds("focus " + to.GetType().Name);
    }

    // ── what still tries: refused where Windows asks the hook ───────────────────────────────────
    private const int WH_CBT = 5, HCBT_ACTIVATE = 5, HCBT_SETFOCUS = 9, GA_ROOT = 2;
    private static IntPtr hook;
    private static readonly Win32.HookProc cbt = Cbt; // held: Windows calls it for the life of the process

    private static IntPtr Cbt(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code == HCBT_ACTIVATE && Holds("activation"))
            return new IntPtr(1);
        // the focus into a window that isn't active would activate it first
        if (code == HCBT_SETFOCUS && wParam != IntPtr.Zero && GetAncestor(wParam, GA_ROOT) != GetActiveWindow() && Holds("SetFocus"))
            return new IntPtr(1);
        return Win32.CallNextHookEx(hook, code, wParam, lParam);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
}
