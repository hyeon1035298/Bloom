using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Search;

/// One place a window can go: a share of the work area (left half, top-right quarter, …) or a move (centre, the next
/// screen). X/Y/W/H are fractions of the work area (also what its icon draws); Kind says when it is not a plain share;
/// a Glyph replaces the drawn icon where a box can't show it (the next screen, restore). Tile: a shorter name under its
/// small picture, among others of its group (null: the name).
internal sealed record Layout(string Key, string Ko, string En, string Words, double X = 0, double Y = 0, double W = 1, double H = 1, string Kind = "share", char Glyph = '\0', Func<string>? Tile = null)
{
    public string Id => "layout:" + Key;

    public string Name => Tr(Ko, En);

    public string TileName => Tile?.Invoke() ?? Name;

    public MatchTarget Match { get; } = MatchTarget.Named(Ko, En, Words);
}

/// 창 배치: puts the window in front onto a part of its screen's work area (the taskbar stays clear), the way Windows'
/// own snapping would, but from the search line or a shortcut. The invisible resize border Windows 10/11 adds around
/// most windows is taken into account, so halves meet edge to edge.
internal static class WindowLayout
{
    private const string Window = "창 window ";

    public static readonly Layout[] All =
    {
        new("left", "왼쪽 절반", "Left Half", Window + "left half 왼쪽 절반 반 좌측 왼편", W: 0.5),
        new("right", "오른쪽 절반", "Right Half", Window + "right half 오른쪽 절반 반 우측 오른편", X: 0.5, W: 0.5),
        new("top", "위쪽 절반", "Top Half", Window + "top half 위쪽 절반 위 상단", H: 0.5),
        new("bottom", "아래쪽 절반", "Bottom Half", Window + "bottom half 아래쪽 절반 아래 하단", Y: 0.5, H: 0.5),
        new("top-left", "왼쪽 위 1/4", "Top Left 1/4", Window + "top left quarter 왼쪽 위 사분의 일 1/4 쿼터", W: 0.5, H: 0.5, Tile: () => Tr("왼쪽 위", "Top Left")),
        new("top-right", "오른쪽 위 1/4", "Top Right 1/4", Window + "top right quarter 오른쪽 위 사분의 일 1/4 쿼터", X: 0.5, W: 0.5, H: 0.5, Tile: () => Tr("오른쪽 위", "Top Right")),
        new("bottom-left", "왼쪽 아래 1/4", "Bottom Left 1/4", Window + "bottom left quarter 왼쪽 아래 사분의 일 1/4 쿼터", Y: 0.5, W: 0.5, H: 0.5, Tile: () => Tr("왼쪽 아래", "Bottom Left")),
        new("bottom-right", "오른쪽 아래 1/4", "Bottom Right 1/4", Window + "bottom right quarter 오른쪽 아래 사분의 일 1/4 쿼터", X: 0.5, Y: 0.5, W: 0.5, H: 0.5, Tile: () => Tr("오른쪽 아래", "Bottom Right")),
        new("left-third", "왼쪽 1/3", "Left 1/3", Window + "left third 왼쪽 삼분의 일 1/3", W: 1 / 3.0),
        new("center-third", "가운데 1/3", "Center 1/3", Window + "center middle third 가운데 중앙 삼분의 일 1/3", X: 1 / 3.0, W: 1 / 3.0),
        new("right-third", "오른쪽 1/3", "Right 1/3", Window + "right third 오른쪽 삼분의 일 1/3", X: 2 / 3.0, W: 1 / 3.0),
        new("left-two-thirds", "왼쪽 2/3", "Left 2/3", Window + "left two thirds 왼쪽 삼분의 이 2/3", W: 2 / 3.0),
        new("right-two-thirds", "오른쪽 2/3", "Right 2/3", Window + "right two thirds 오른쪽 삼분의 이 2/3", X: 1 / 3.0, W: 2 / 3.0),
        new("maximize", "최대화", "Maximize", Window + "maximize full screen 최대화 전체 화면 크게 꽉", Kind: "max"),
        new("almost", "거의 최대화", "Almost Maximize", Window + "almost maximize large 거의 최대화 크게 여백", X: 0.05, Y: 0.05, W: 0.9, H: 0.9),
        new("center", "가운데로", "Center", Window + "center middle 가운데 중앙 가운데로", X: 0.25, Y: 0.2, W: 0.5, H: 0.6, Kind: "center", Tile: () => Tr("가운데", "Center")),
        new("next-screen", "다음 화면으로", "Move to Next Display", Window + "next screen monitor display move 다음 화면 모니터 옮기기 다른 화면", Kind: "next", Glyph: '\uE7F4', Tile: () => Tr("다음 화면", "Next Display")),
        new("restore", "원래 크기로", "Restore Size", Window + "restore unmaximize 원래 크기 되돌리기 복원", Kind: "restore", Glyph: '\uE73F'),
        new("always-on-top", "항상 위", "Always on top", Window + "topmost pin 고정 맨 위", Kind: "topmost", Glyph: G.Pin),
    };

    public static Layout? Find(string id) => Array.Find(All, l => l.Id == id);

    /// The window a layout goes to: the one in front, or — while Bloom itself is in front (the launcher) — the one that
    /// was in front before it. Never the desktop, the taskbar or a Bloom window.
    public static IntPtr Target(IntPtr before)
    {
        IntPtr fg = Win32.GetForegroundWindow();
        _ = Win32.GetWindowThreadProcessId(fg, out uint pid);
        IntPtr h = GetAncestor(pid == Environment.ProcessId ? before : fg, 2 /* GA_ROOT */);
        return Movable(h) ? h : IntPtr.Zero;
    }

    private static bool Movable(IntPtr h)
    {
        if (h == IntPtr.Zero || !Win32.IsWindow(h) || !Win32.IsWindowVisible(h)) return false;
        if (Win32.GetWindowThreadProcessId(h, out uint pid) == 0 || pid == Environment.ProcessId) return false;
        var cls = new System.Text.StringBuilder(64);
        _ = Win32.GetClassName(h, cls, cls.Capacity);
        return cls.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    public static WindowAnswer Apply(Layout l, IntPtr h)
    {
        if (!Movable(h)) return WindowAnswer.Gone;
        if (Win32.IsHungAppWindow(h)) return WindowAnswer.Refused;
        switch (l.Kind)
        {
            case "topmost":
                return ToggleTop(h) ? WindowAnswer.Done : WindowAnswer.Refused;
            case "max":
                return OpenWindows.Maximize(h);
            case "restore":
                Win32.ShowWindow(h, Win32.SW_RESTORE);
                if (IsZoomed(h) || Win32.IsIconic(h)) return WindowAnswer.Refused;
                break;
            case "center":
                Unmax(h);
                if (!Win32.GetWindowRect(h, out var r) || !Place(h, Centred(Box(Work(h)), Box(r).Size), false)) return WindowAnswer.Refused;
                break;
            case "next":
                var screens = Screens();
                if (screens.Count == 1) return WindowAnswer.SingleDisplay;
                if (screens.Count == 0 || !NextScreen(h, screens)) return WindowAnswer.Refused;
                break;
            default:
                Unmax(h);
                if (!Place(h, Share(Box(Work(h)), l.X, l.Y, l.W, l.H), true)) return WindowAnswer.Refused;
                break;
        }
        Win32.ForceForeground(h);
        return WindowAnswer.Done;
    }

    public static bool OnTop(IntPtr h) => h != IntPtr.Zero && (Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64() & 8 /* WS_EX_TOPMOST */) != 0;

    /// Only the Z order changes, even for a minimized window. Windows can leave an elevated window as it was.
    private static bool ToggleTop(IntPtr h)
    {
        bool was = OnTop(h);
        return Win32.SetWindowPos(h, was ? Win32.HWND_NOTOPMOST : Win32.HWND_TOPMOST, 0, 0, 0, 0,
            Win32.SWP_NOACTIVATE | Win32.SWP_NOMOVE | Win32.SWP_NOSIZE) && OnTop(h) != was;
    }

    /// The same share of the next screen (by position, left to right), keeping its maximized state.
    private static bool NextScreen(IntPtr h, List<LayoutPlan.Screen> screens)
    {
        var now = Box(Work(h));
        if (now.Width == 0 || now.Height == 0) return false;
        var to = screens[(screens.FindIndex(s => s.Work.TopLeft == now.TopLeft) + 1) % screens.Count].Work;
        bool max = IsZoomed(h);
        Unmax(h);
        bool moved = Win32.GetWindowRect(h, out var r) && Place(h, Carried(Box(r), now, to), false);
        if (max) Win32.ShowWindow(h, 3 /* SW_MAXIMIZE */);
        return moved && (!max || IsZoomed(h));
    }

    // ── where a window goes, in pixels: for the move and for its picture (LayoutPlan) ────────────
    /// A share of the work area, in fractions of it, its edges on whole pixels so that halves meet.
    internal static Rect Share(Rect work, double x, double y, double w, double h)
    {
        double left = work.Left + Math.Round(work.Width * x), top = work.Top + Math.Round(work.Height * y);
        return new(left, top, work.Left + Math.Round(work.Width * (x + w)) - left, work.Top + Math.Round(work.Height * (y + h)) - top);
    }

    /// A window of that size in the middle of the work area, made smaller where it is larger than it.
    internal static Rect Centred(Rect work, Size size)
    {
        double w = Math.Min(size.Width, work.Width), h = Math.Min(size.Height, work.Height);
        return new(work.Left + Math.Floor((work.Width - w) / 2), work.Top + Math.Floor((work.Height - h) / 2), w, h);
    }

    /// A window on work area `from` in the same part of `to`: a left half stays a left half.
    internal static Rect Carried(Rect window, Rect from, Rect to)
    {
        static double Part(double length, double of, double on) => Math.Truncate(length / of * on);
        return new(to.Left + Part(window.Left - from.Left, from.Width, to.Width), to.Top + Part(window.Top - from.Top, from.Height, to.Height),
            Math.Min(to.Width, Part(window.Width, from.Width, to.Width)), Math.Min(to.Height, Part(window.Height, from.Height, to.Height)));
    }

    private static Rect Box(Win32.RECT r) => new(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));

    /// The monitors in the order 다음 화면 goes through them: left to right, those over one another top to bottom.
    private static List<LayoutPlan.Screen> Screens()
    {
        var screens = new List<LayoutPlan.Screen>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr mon, IntPtr _, ref Win32.RECT _, IntPtr _) =>
        {
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(mon, ref info)) screens.Add(new(Box(info.rcMonitor), Box(info.rcWork)));
            return true;
        }, IntPtr.Zero);
        screens.Sort((p, q) => p.Work.Left != q.Work.Left ? p.Work.Left.CompareTo(q.Work.Left) : p.Work.Top.CompareTo(q.Work.Top));
        return screens;
    }

    /// The monitors and window `h` (IntPtr.Zero: none) as they are now. Only reads.
    public static LayoutPlan Plan(IntPtr h)
    {
        var screens = Screens();
        if (h == IntPtr.Zero || screens.Count == 0) return new(screens, null);
        var work = Box(Work(h));
        int on = Math.Max(0, screens.FindIndex(s => s.Work.TopLeft == work.TopLeft));
        bool max = IsZoomed(h), min = Win32.IsIconic(h);
        var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        // Windows' own record of the size to go back to; a window as it is, by what is seen of it
        var normal = (max || min) && GetWindowPlacement(h, ref placement) ? Box(placement.rcNormalPosition) : Seen(h);
        return new(screens, new(min ? null : max ? screens[on].Work : normal, normal, max, on));
    }

    /// The window as it is seen, or its whole rectangle when Windows doesn't say.
    private static Rect Seen(IntPtr h) => Win32.SeenBounds(h) is { } seen ? Box(seen) : Win32.GetWindowRect(h, out var r) ? Box(r) : new Rect();

    private static void Unmax(IntPtr h)
    {
        if (IsZoomed(h) || Win32.IsIconic(h)) Win32.ShowWindow(h, Win32.SW_RESTORE);
    }

    private static Win32.RECT Work(IntPtr h)
    {
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        Win32.GetMonitorInfo(Win32.MonitorFromWindow(h, Win32.MONITOR_DEFAULTTONEAREST), ref info);
        return info.rcWork;
    }

    /// Moves the window so what can be seen of it fills the box: the invisible border (window rect − DWM's frame
    /// bounds) is added back on each side.
    private static bool Place(IntPtr h, Rect to, bool fit)
    {
        if (to.Width <= 0 || to.Height <= 0) return false;
        int x = (int)to.X, y = (int)to.Y, w = (int)to.Width, hgt = (int)to.Height;
        int l = 0, t = 0, r = 0, b = 0;
        if (fit && Win32.GetWindowRect(h, out var outer) && Win32.SeenBounds(h) is { } seen)
        {
            l = seen.Left - outer.Left;
            t = seen.Top - outer.Top;
            r = outer.Right - seen.Right;
            b = outer.Bottom - seen.Bottom;
        }
        return Win32.SetWindowPos(h, IntPtr.Zero, x - l, y - t, w + l + r, hgt + t + b, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public Win32.POINT ptMinPosition, ptMaxPosition;
        public Win32.RECT rcNormalPosition;
    }
}
