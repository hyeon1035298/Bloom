using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Search;

/// One top-level window the user could switch to.
internal sealed class OpenWindow
{
    public IntPtr Handle;
    public string Title = "";
    public string? Exe; // the program's path (for the icon), the real app for Store apps
    public string App = ""; // the program's own name ("Google Chrome"), else its file name
    public string? AppId; // the AppUserModelID it carries, or its Store app's (AppWindows)
    public bool Minimized;
    public bool OtherDesktop;
    public MatchTarget Match = null!;
}

/// The windows Alt+Tab would show, front to back: visible, titled, not owned and not tool windows (unless they ask for a
/// place on the taskbar), never Bloom's own. Those on other desktops follow the current one's. Read again at most
/// every 1.5 s.
internal static class OpenWindows
{
    private static readonly BackgroundSnapshot<List<OpenWindow>> snapshot = new(new(), Scan, 1500, "open windows");
    private static readonly Dictionary<(uint Pid, long Started), (string? exe, string app, string? id)> programs = new();

    public static int Count => madeUp?.Count ?? (Demo.On ? 0 : snapshot.Current.Count);
    public static event Action? Updated { add => snapshot.Updated += value; remove => snapshot.Updated -= value; }

    public static List<OpenWindow> List(bool fresh = false)
    {
        if (madeUp is { } made) return made;
        if (Demo.On) return new(); // recording mode: no window titles of this PC
        if (fresh) snapshot.Invalidate();
        return snapshot.Read();
    }

    /// Session lookup, the player and PC actions only see this desktop. Restart checks all desktops so it can
    /// refuse to close just part of an app.
    public static async Task<List<OpenWindow>> Refresh(bool includeOtherDesktops = false)
    {
        var open = madeUp is not null || Demo.On ? List() : await snapshot.Refresh().ConfigureAwait(false);
        return !includeOtherDesktops && open.Count > 0 && open[^1].OtherDesktop ? open.FindAll(w => !w.OtherDesktop) : open;
    }

    private static List<OpenWindow>? madeUp;

    /// QA pictures and tests: these windows in the place of the PC's own; null gives those back.
    public static void SetForQa(List<OpenWindow>? windows) => madeUp = windows;

    private static List<OpenWindow> Scan()
    {
        var list = new List<OpenWindow>();
        List<OpenWindow>? others = null;
        using var desktops = new VirtualDesktops();
        uint me = (uint)Environment.ProcessId;
        var seen = new HashSet<(uint, long)>();
        Win32.EnumWindows((h, _) =>
        {
            if (!Switchable(h, out bool cloaked)) return true;
            if (Win32.GetWindowThreadProcessId(h, out uint pid) == 0 || pid == me) return true;
            string title = Text(h);
            if (title.Length == 0 || (cloaked && !desktops.Elsewhere(h))) return true;
            var (exe, app, id) = Program(h, pid, seen);
            var into = cloaked ? others ??= [] : list;
            into.Add(new OpenWindow
            {
                Handle = h,
                Title = title,
                Exe = exe,
                App = app,
                AppId = AppIds.OfWindow(h) ?? id,
                Minimized = Win32.IsIconic(h),
                OtherDesktop = cloaked,
                Match = new MatchTarget(title, new[] { app, exe is null ? "" : Path.GetFileNameWithoutExtension(exe) }),
            });
            return true;
        }, IntPtr.Zero);
        if (others is not null) list.AddRange(others);
        // programs that ended leave the name cache
        foreach (var process in new List<(uint, long)>(programs.Keys))
            if (!seen.Contains(process)) programs.Remove(process);
        return Kept(list, snapshot.Current);
    }

    /// The list just read, or `kept` when it names the same windows the same way (order, titles, programs, state, desktop):
    /// the snapshot then stands, so no Updated draws the lists again for nothing.
    internal static List<OpenWindow> Kept(List<OpenWindow> read, List<OpenWindow> kept)
    {
        if (read.Count != kept.Count) return read;
        for (int i = 0; i < read.Count; i++)
        {
            OpenWindow a = read[i], b = kept[i];
            if (a.Handle != b.Handle || a.Title != b.Title || a.Exe != b.Exe || a.App != b.App || a.AppId != b.AppId
                || a.Minimized != b.Minimized || a.OtherDesktop != b.OtherDesktop) return read;
        }
        return kept;
    }

    /// Forgets the list so the next one is read now (after closing a window).
    public static void Invalidate() => snapshot.Invalidate();

    private static bool Switchable(IntPtr h, out bool cloaked)
    {
        cloaked = false;
        if (!Win32.IsWindowVisible(h)) return false;
        long ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64();
        if ((ex & Win32.WS_EX_APPWINDOW) == 0) // one that asks for a button on the taskbar gets it, whatever else it is
        {
            if (Win32.GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return false;
            if ((ex & (Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE)) != 0) return false;
        }
        if (Win32.DwmGetWindowAttribute(h, Win32.DWMWA_CLOAKED, out int cloak, sizeof(int)) == 0 && cloak != 0)
        {
            if (cloak != 2 /* DWM_CLOAKED_SHELL */) return false; // not an app-hidden or suspended window
            cloaked = true;
        }
        var cls = new StringBuilder(64);
        _ = Win32.GetClassName(h, cls, cls.Capacity);
        return cls.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    private static string Text(IntPtr h)
    {
        int n = Win32.GetWindowTextLength(h);
        if (n <= 0) return "";
        var sb = new StringBuilder(n + 1);
        _ = Win32.GetWindowText(h, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    /// The program behind a window; a Store app's frame (ApplicationFrameHost) is looked through to the app inside.
    /// Kept by the process and when it started, for another gets its number once it ended. Marks the processes it used as
    /// seen, so the name cache keeps them.
    private static (string? exe, string app, string? id) Program(IntPtr h, uint pid, HashSet<(uint, long)> seen)
    {
        var process = (pid, Win32.ProcessStarted(pid));
        seen.Add(process);
        if (programs.TryGetValue(process, out var known)) return known;
        string? exe = Win32.ProcessPath(pid);
        if (exe is not null && Hosts(exe))
        {
            // one frame process hosts every Store app, so its pid is never cached: the app inside is found per window
            // on each scan, and cached under the app's own pid
            if (Inside(h, pid) is not { } inner) return (exe, Describe(exe), null);
            (pid, exe) = inner;
            process = (pid, Win32.ProcessStarted(pid));
            seen.Add(process);
            if (programs.TryGetValue(process, out var hosted)) return hosted;
        }
        return programs[process] = exe is null ? (null, "", null) : (exe, Describe(exe), AppIds.OfProcess(pid, exe));
    }

    /// The program that draws the frame round every Store app.
    private static bool Hosts(string exe) => Path.GetFileName(exe).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);

    /// The Store app inside the frame `h` of the process `pid`; null when it can't be told.
    private static (uint Pid, string Exe)? Inside(IntPtr h, uint pid)
    {
        (uint, string)? inner = null;
        Win32.EnumChildWindows(h, (c, _) =>
        {
            if (Win32.GetWindowThreadProcessId(c, out uint cpid) == 0 || cpid == pid) return true;
            if (Win32.ProcessPath(cpid) is { } exe) inner = (cpid, exe);
            return inner is null;
        }, IntPtr.Zero);
        return inner;
    }

    /// The name of the program behind one window, of any kind; null when it can't be asked. Read from the program's file
    /// and not kept, for a thread that may wait.
    public static string? NameOf(IntPtr h)
    {
        if (Win32.GetWindowThreadProcessId(h, out uint pid) == 0 || Win32.ProcessPath(pid) is not { } exe) return null;
        return Describe(Hosts(exe) && Inside(h, pid) is { } inner ? inner.Exe : exe);
    }

    private static string Describe(string exe)
    {
        string bare = Path.GetFileNameWithoutExtension(exe);
        try
        {
            string? d = FileVersionInfo.GetVersionInfo(exe).FileDescription?.Trim();
            return string.IsNullOrEmpty(d) || d.Length > 48 ? bare : d;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return bare;
        }
    }

    /// To the front, restored first when minimized.
    public static WindowAnswer Switch(IntPtr h)
    {
        if (!Alive(h) || !Win32.IsWindowVisible(h)) return WindowAnswer.Gone;
        if (Win32.Cloaked(h) && snapshot.Current.Exists(w => w.Handle == h && w.OtherDesktop)) return WindowAnswer.OtherDesktop;
        if (Win32.IsIconic(h))
        {
            if (!Show(h, Win32.SW_RESTORE, w => !Win32.IsIconic(w)))
            {
                Win32.ForceForeground(h);
                Win32.SwitchToThisWindow(h); // what Alt+Tab does, open to any window
                return Eventually.Is(() => !Win32.IsIconic(h), RestoreMost, 10) ? WindowAnswer.Done : WindowAnswer.Refused;
            }
        }
        else if (Win32.GetWindowRect(h, out var r) && r is { Left: MinimizedAt, Top: MinimizedAt }) // shown again, but not brought back
        {
            bool maximized = Win32.IsZoomed(h);
            Win32.ShowWindow(h, Win32.SW_RESTORE, wait: !Win32.IsHungAppWindow(h));
            if (maximized) Win32.ShowWindow(h, SwMaximize, wait: !Win32.IsHungAppWindow(h));
        }
        Win32.ForceForeground(h);
        return WindowAnswer.Done;
    }

    private const int SwMaximize = 3, SwMinimize = 6;
    private const int MinimizedAt = -32000; // where Windows keeps minimized windows, outside every screen
    private const int RestoreMost = 300; // ms

    /// Asks the window to close (the app may ask to save first).
    public static WindowAnswer Close(IntPtr h)
    {
        bool asked = Win32.PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
        Invalidate();
        return asked ? WindowAnswer.Done : Alive(h) ? WindowAnswer.Refused : WindowAnswer.Gone;
    }

    public static WindowAnswer Minimize(IntPtr h) =>
        !Alive(h) ? WindowAnswer.Gone : Show(h, SwMinimize, w => Win32.IsIconic(w) || !Win32.IsWindowVisible(w)) ? WindowAnswer.Done : WindowAnswer.Refused;

    public static WindowAnswer Maximize(IntPtr h)
    {
        if (!Alive(h)) return WindowAnswer.Gone;
        bool shown = Show(h, SwMaximize, Win32.IsZoomed);
        Win32.ForceForeground(h);
        return shown ? WindowAnswer.Done : WindowAnswer.Refused;
    }

    /// Gives the window a ShowWindow command; false when it is not `asAsked` after it: Windows drops one for a program run as
    /// administrator without a word. A window that hangs would hold this thread too: it does it when it answers again.
    private static bool Show(IntPtr h, int command, Func<IntPtr, bool> asAsked)
    {
        bool answers = !Win32.IsHungAppWindow(h);
        Win32.ShowWindow(h, command, wait: answers);
        return !answers || asAsked(h);
    }

    public static bool Alive(IntPtr h) => Win32.IsWindow(h);
}
