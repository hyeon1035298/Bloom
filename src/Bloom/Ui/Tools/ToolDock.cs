using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The tool windows (메모 · 타이머 · 계산기 · 클립보드): which are open, which are attached to the launcher and where,
/// and the group they make with it. A tool opened while nothing was put by hand joins a column on the launcher's
/// right (the launcher's height shared); once a tool is dragged or sized, every attached one keeps the place it has
/// (free: an offset from the launcher, in dip at 100 %). Attached tools show and hide with the launcher and keep it
/// open while you work in them (it isn't pinned for that: a click outside the group lets both go); floating ones live
/// on their own, not on top of other windows until their 항상 위 is switched on. Settings.Tools remembers them across
/// starts.
internal sealed class ToolDock
{
    private readonly Host host;
    private readonly List<ToolWindow> windows = new(); // in order along each edge

    /// The tools, as the launcher's 도구 menu (Ctrl+J) lists them.
    public static readonly (string key, string name, char glyph)[] Kinds =
    {
        ("notes", Tr("메모", "Notes"), G.Document),
        ("timers", Tr("타이머와 알림", "Timers and reminders"), G.Stopwatch),
        ("calc", Tr("계산기", "Calculator"), G.Calculator),
        ("clipboard", Tr("클립보드", "Clipboard"), G.Paste),
        ("keys", Tr("단축키", "Shortcuts"), G.Keyboard),
        ("player", Tr("미니 플레이어", "Mini Player"), Music.PlayerGlyph.Music),
    };

    public ToolDock(Host host)
    {
        this.host = host;
        Theme.ScaleChanged += (from, to) =>
        {
            // floating ones grow or shrink from their top-left corner; attached ones take the launcher's new size
            foreach (var w in windows.Where(w => w.Edge is null && w.Handle != IntPtr.Zero))
            {
                var r = w.Rect;
                w.PlaceAt(r.Left, r.Top, (int)Math.Round((r.Right - r.Left) * to / from), (int)Math.Round((r.Bottom - r.Top) * to / from));
            }
            Layout();
            if (windows.Exists(w => w.Edge is null)) Save();
        };
    }

    private Launcher L => host.Window;

    /// 홈 편집's panel (Launcher.HomePanel.cs), one of the group while it is out: the attached tools step aside for it.
    public HomePanel? Panel { get; set; }

    private HomePanel? Out => Panel is { Away: false } panel ? panel : null;

    /// The windows that come, go and look active with the launcher.
    private IEnumerable<Window> Members => windows.Where(w => w.Edge is not null).Concat<Window>(Panel is { } panel ? [panel] : []);

    private static IntPtr HandleOf(Window w) => new WindowInteropHelper(w).Handle;

    /// QA: the open tool windows, in order.
    public IReadOnlyList<ToolWindow> WindowsForQa => windows;
    internal Win32.RECT[]? ScreensForQa { get; set; }

    public void RefreshNameSizes()
    {
        foreach (var tool in windows) tool.RefreshNameSize();
    }

    public bool IsOpen(string key) => windows.Exists(w => w.Tool.Key == key);

    public ToolWindow? Find(string key) => windows.Find(w => w.Tool.Key == key);

    private ITool Make(string key, string? state) => key switch
    {
        "notes" => new NotesTool(state),
        "timers" => new TimerTool(),
        "calc" => MakeCalc(state),
        "keys" => new KeysTool(host),
        "player" => new PlayerTool(L.FindMusic, state),
        _ => new ClipTool(host),
    };

    private static CalcTool MakeCalc(string? sum)
    {
        var calc = new CalcTool();
        if (sum is { Length: > 0 }) calc.Take(sum);
        return calc;
    }

    /// The 도구 menu: open one beside the launcher, or close it.
    public void Toggle(string key)
    {
        if (Find(key) is { } w) Close(w);
        else Open(key);
    }

    /// Opens a tool (attached beside the launcher when it shows, else floating near the middle) and puts the keyboard
    /// in it; an open one comes forward. 메모 with a note (its id in `state`) shows that note, 계산기 with a sum goes on
    /// with it.
    public void Open(string key, string? state = null)
    {
        if (Find(key) is { } open)
        {
            if (state is not null && open.Tool is NotesTool notes) notes.Show(state);
            else if (state is { Length: > 0 } && open.Tool is CalcTool calc) calc.Take(state);
            // an attached tool comes with the launcher: alone it stood where the launcher last was, kept on top, or
            // off-screen and holding the keyboard when the launcher hadn't shown since the start (Explorer's 연결 프로그램)
            if (open.Edge is not null && !L.IsShowing) host.Summon();
            Front(open);
            return;
        }
        var w = new ToolWindow(this, Make(key, state), null, false);
        windows.Add(w);
        if (L.IsShowing) AttachNew(w);
        else Float(w, null);
        Front(w);
        Save();
    }

    /// For the AI: a tool brought up beside where the user chats — attached to the launcher when it shows, else against
    /// the AI 채팅 window's right edge (`chat`), else near the middle — without taking the keyboard from the chat.
    /// 메모 with a note shows that note.
    public void ShowBeside(string key, string? note, IntPtr chat)
    {
        if (Find(key) is { } open)
        {
            if (note is not null && open.Tool is NotesTool notes) notes.Show(note);
            if (!open.IsVisible && (open.Edge is null || L.IsShowing)) open.Show();
            return;
        }
        var w = new ToolWindow(this, Make(key, note), null, false);
        windows.Add(w);
        if (L.IsShowing) AttachNew(w);
        else if (chat != IntPtr.Zero && Win32.GetWindowRect(chat, out var cr))
        {
            new WindowInteropHelper(w).EnsureHandle();
            double dpi = Dpi(chat), k = dpi * Theme.Scale;
            int gap = ToolJoin.Spacing(k), width = (int)(w.Opens.Width * k), height = Math.Min(cr.Bottom - cr.Top, (int)((w.Tool is IWholeTool ? w.Opens.Height : 520) * k));
            var wa = WorkArea((cr.Left + cr.Right) / 2, (cr.Top + cr.Bottom) / 2);
            int x = cr.Right + gap + width <= wa.Right ? cr.Right + gap : Math.Max(wa.Left, cr.Left - gap - width);
            Float(w, new ToolPlace { X = x, Y = Math.Max(wa.Top, cr.Top), W = width, H = height });
        }
        else Float(w, null);
        if (!w.IsVisible) w.Show();
        Save();
    }

    private void Front(ToolWindow w)
    {
        Pressed(w);
        if (!w.IsVisible) w.Show();
        Unattended.Activate(w);
        w.Tool.FocusFirst();
    }

    public void Close(ToolWindow w)
    {
        Closed(w);
        w.Close();
        Layout();
        Save();
        if (w.Edge is not null && L.IsShowing) Unattended.Activate(L);
    }

    /// A tool window that closed without the dock closing it (Alt+F4, Windows ending the session): off the list, so
    /// nothing lays it out, asks its handle or keeps its tool alive. Settings.Tools is left as it is: when the session
    /// ends every window closes after the places were written, and those tools open again with the next run.
    public void Closed(ToolWindow w) => windows.Remove(w);

    /// The attach button on a tool's head: attached → floating beside where it was; floating → beside the launcher.
    public void ToggleAttach(ToolWindow w)
    {
        if (w.Edge is not null)
        {
            var r = w.Rect;
            int height = w.Spot is { } spot ? (int)Math.Round(spot.H * Dpi(L.Handle) * Theme.Scale) : r.Bottom - r.Top;
            Detach(w);
            int step = (int)(24 * Dpi(w.Handle));
            Float(w, new ToolPlace { X = r.Left + step, Y = r.Top + step, W = r.Right - r.Left, H = height });
        }
        else
        {
            if (!L.IsShowing) host.Summon(); // the launcher comes, then the tool joins it
            AttachNew(w);
            if (w.Edge is null) L.ShowToast(Tr("런처 옆에 붙일 자리가 없습니다. 런처를 옮겨 보세요.", "No room beside the launcher. Try moving it."));
        }
        Save();
    }

    /// Remember only the part added by opening the panel. A hand resize changes the
    /// current height, not that addition. An automatic column shares its room instead.
    public void Grow(ToolWindow w)
    {
        if (w.IsVisible && w.Edge is (null or "free"))
        {
            var r = w.Rect;
            var work = WorkArea((r.Left + r.Right) / 2, w.Edge is null ? (r.Top + r.Bottom) / 2 : r.Top + 20);
            double k = Dpi(w.Edge is null ? w.Handle : L.Handle) * Theme.Scale;
            int Pixels(double dip) => (int)Math.Round(dip * k);
            int height = w.Spot is { } at ? Pixels(at.H) : r.Bottom - r.Top;
            int by = -w.Grown, top = r.Top;
            w.Grown = 0;
            if (w.OpenHeight is { } open)
            {
                int limit = Math.Max(height, work.Bottom - work.Top);
                double current = w.Spot?.H ?? height / k;
                double target = OnMonitor.Fit(open, current, limit / k);
                by = (int)Math.Round(target - current);
                if (height + Pixels(by) > limit) by--;
                int high = height + Pixels(by);
                top = w.Edge is null ? FloatingTop(work, r.Top, high) : (int)OnMonitor.Fit(r.Top, work.Top, work.Bottom, high);
                if (Covers(w, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, top, high))
                    (by, top) = (0, r.Top);
                w.Grown = by;
            }
            if (w.Spot is { } spot) spot.H = Math.Max((int)w.MinHeight, spot.H + by);
            else w.PlaceAt(r.Left, top, r.Right - r.Left, Math.Max(Pixels(w.MinHeight), height + Pixels(by)));
        }
        if (w.Edge is not null) Layout();
        Save();
    }

    // A panel can rise over its own launcher, but not a neighbouring tool it did not already cover.
    private bool Covers(ToolWindow w, int x, int y, int width, int height, int top, int high) =>
        Others(w, includeLauncher: w.Edge is null).Exists(o => o.Left < x + width && o.Right > x &&
            o.Top < top + high && o.Bottom > top && !(o.Top < y + height && o.Bottom > y));

    internal static int FloatingTop(Win32.RECT work, int y, int height) =>
        Math.Max(Math.Min(y, work.Bottom - height), Math.Min(y, work.Top));

    private void Attach(ToolWindow w, string edge)
    {
        w.SetEdge(edge);
        Layout();
    }

    private void Detach(ToolWindow w)
    {
        w.SetEdge(null);
        Layout();
    }

    /// A tool joining the launcher. One that floats has the size it was left at and keeps it, in the first open spot
    /// beside the launcher (right, then left, top down), as a tool dropped there by hand does; only with no room for that
    /// is it made no higher than the launcher. A new one goes in the column on the launcher's right while every attached
    /// tool is laid out there, and once they were put by hand, in the first open spot at the size it opens at. With no
    /// room at all, a tool on the screen stays where it floats and a new one opens at the default floating position.
    private void AttachNew(ToolWindow w)
    {
        bool sized = w.IsVisible && L.IsShowing;
        if (!sized && !windows.Exists(o => o != w && o.Edge == "free"))
        {
            Attach(w, "right");
            return;
        }
        new WindowInteropHelper(w).EnsureHandle();
        Win32.GetWindowRect(L.Handle, out var lr);
        double dpi = Dpi(L.Handle), k = dpi * Theme.Scale, own = Dpi(w.Handle) * Theme.Scale;
        var live = w.Rect;
        int gap = ToolJoin.Spacing(k), width = sized ? (int)Math.Round((live.Right - live.Left) / own * k) : (int)(w.Opens.Width * k);
        double high = sized || w.OpenHeight is not null && w.IsVisible ? (live.Bottom - live.Top) / own : w.Opens.Height;
        int whole = (int)Math.Round(high * k), within = Math.Min(whole, lr.Bottom - lr.Top);
        var wa = WorkArea((lr.Left + lr.Right) / 2, (lr.Top + lr.Bottom) / 2);
        var taken = windows.Where(o => o != w && o.Edge is not null && o.IsVisible).Select(o => o.Rect).Append(lr).ToList();
        bool Open(Win32.RECT c) => c.Left >= wa.Left && c.Right <= wa.Right && c.Top >= wa.Top && c.Bottom <= wa.Bottom
            && !taken.Exists(o => c.Left < o.Right + gap && c.Right > o.Left - gap && c.Top < o.Bottom + gap && c.Bottom > o.Top - gap);
        foreach (int height in sized && whole > within ? new[] { whole, within } : new[] { within })
            foreach (int x in new[] { lr.Right + gap, lr.Left - gap - width })
                foreach (int y in taken.Select(o => o.Bottom + gap).Prepend(lr.Top).OrderBy(v => v))
                {
                    var c = new Win32.RECT { Left = x, Top = y, Right = x + width, Bottom = y + height };
                    if (!Open(c) || !taken.Exists(o => ToolJoin.Joined(c, o, gap))) continue;
                    Pin(w, c);
                    w.Cut((int)Math.Round(high) - w.Spot!.H);
                    Layout();
                    return;
                }
        if (!w.IsVisible) Float(w, null);
    }

    /// Only the moved tool gets a new offset. The first hand placement also freezes
    /// the automatic column or row, using its boxes before the screen clamp.
    private void Pin(ToolWindow moved, Win32.RECT? target = null)
    {
        if (!L.IsShowing) return;
        Win32.GetWindowRect(L.Handle, out var home);
        double k = Dpi(L.Handle) * Theme.Scale;
        var size = L.ToolLayoutSize;
        var others = windows.Where(w => w != moved && w.Edge is not null && w.IsVisible).ToList();
        foreach (var w in others.Where(w => w.Edge != "free"))
        {
            var box = w.BeforeClamp;
            string hang = box.Left > home.Right ? "right" : w.Edge == "bottom" && box.Top > home.Bottom ? "bottom" : "none";
            w.Spot = ToolJoin.Pin(box, home, size, k, others.Where(o => o.Spot is not null)
                .Select(o => (o.Spot!, o.BeforeClamp, o.BeforeClamp)), hang);
            w.SetEdge("free");
        }
        moved.Spot = ToolJoin.Pin(target ?? moved.Rect, home, size, k, others.Where(o => o.Spot is not null)
            .Select(o => (o.Spot!, o.Rect, o.BeforeClamp)), moved.Spot?.Hang);
        moved.SetEdge("free");
    }

    /// Restore the live pixels as long as the title is on a screen. Keep the whole tool inside only when
    /// Bloom chose the position (a new tool, a detachment or a missing screen).
    private void Float(ToolWindow w, ToolPlace? at, bool restore = false)
    {
        new WindowInteropHelper(w).EnsureHandle();
        double k = Dpi(w.Handle) * Theme.Scale;
        int width = at is { W: > 0 } ? at.W : (int)(w.Opens.Width * k), height = at is { H: > 0 } ? at.H : (int)(w.Opens.Height * k);
        int x, y;
        bool offstage = ScreensForQa is null && OnMonitor.Offstage(at?.X ?? w.Left);
        if (at is not null && (!restore || offstage || OnScreen(at.X + width / 2, at.Y + 20)))
        {
            x = at.X;
            y = at.Y;
        }
        else if (offstage)
        {
            x = (int)w.Left;
            y = (int)w.Top;
        }
        else
        {
            Win32.GetCursorPos(out var p);
            var wa = WorkArea(p.X, p.Y);
            x = wa.Left + (wa.Right - wa.Left - width) * 3 / 4;
            y = wa.Top + (wa.Bottom - wa.Top - height) / 3;
            restore = false;
        }
        if (!offstage)
        {
            var work = WorkArea(x + width / 2, y + 20);
            int requested = height;
            (x, y, width, height) = FloatingBounds(work, x, y, width, height, restore);
            w.Cut((int)Math.Round((requested - height) / k));
        }
        w.PlaceAt(x, y, width, height);
        if (!w.IsVisible) w.Show();
    }

    // A title under the taskbar is on the monitor but outside its work area.
    internal static (int x, int y, int width, int height) FloatingBounds(Win32.RECT work, int x, int y, int width, int height, bool restore) =>
        restore && Inside(work, x + width / 2, y + 20) ? (x, y, width, height) : OnMonitor.Within(work, x, y, width, height);

    /// The attached tools around the launcher: the ones put by hand at their offsets; the ones laid out along an edge
    /// in a column on the right or left (Shared: the launcher's height) or a row underneath (its width shared), a side
    /// with no room on the screen going to the other one.
    public void Layout() => Layout(null);

    private void Layout((int w, int h)? size)
    {
        if (windows.Count == 0 && Panel is null) return;
        if (!L.IsShowing || L.Handle == IntPtr.Zero)
        {
            HideAll();
            return;
        }
        Win32.GetWindowRect(L.Handle, out var r);
        double dpi = Dpi(L.Handle), k = dpi * Theme.Scale;
        var wa = WorkArea((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        if (Out is { } panel)
        {
            HideAll(but: panel);
            panel.Follow(r, wa, k);
            if (!panel.IsVisible) panel.Show();
            return;
        }
        if (Panel is { IsVisible: true } waiting) waiting.Hide();
        int gap = ToolJoin.Spacing(k);
        // Place neighbours first so an open panel can avoid them on the first layout after a restart too.
        var free = windows.Where(w => w.Edge == "free" && w.Spot is not null)
            .OrderBy(w => w.OpenHeight is not null).ToList();
        if (free.Count > 0)
        {
            var basis = size ?? L.ToolLayoutSize;
            var boxes = free.ConvertAll(w => ToolJoin.Project(w.Spot!, r, basis, k));
            for (int i = 0; i < free.Count; i++)
            {
                var w = free[i];
                new WindowInteropHelper(w).EnsureHandle();
                var box = ToolJoin.Align(boxes[i], r, boxes, gap);
                PlaceTool(w, box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top, wa);
                if (!w.IsVisible) w.Show();
            }
        }
        foreach (string edge in new[] { "right", "left", "bottom" })
        {
            var on = windows.Where(w => w.Edge == edge).ToList();
            var heights = Shared(on, r.Bottom - r.Top - gap * (on.Count - 1), k);
            int next = r.Top;
            for (int i = 0; i < on.Count; i++)
            {
                var w = on[i];
                new WindowInteropHelper(w).EnsureHandle();
                int x, y, width, height;
                if (edge == "bottom")
                {
                    width = (r.Right - r.Left - gap * (on.Count - 1)) / on.Count;
                    height = (int)(260 * k);
                    x = r.Left + i * (width + gap);
                    y = r.Bottom + gap + height <= wa.Bottom ? r.Bottom + gap : r.Top - gap - height;
                }
                else
                {
                    width = (int)(300 * k);
                    height = heights[i];
                    y = next;
                    next += height + gap;
                    bool right = edge == "right" ? r.Right + gap + width <= wa.Right || r.Left - gap - width < wa.Left : r.Left - gap - width < wa.Left;
                    x = right ? r.Right + gap : r.Left - gap - width;
                }
                PlaceTool(w, x, y, width, height, wa);
                if (!w.IsVisible) w.Show();
            }
        }
    }

    /// `room` px of a column shared out: evenly, except that a tool which is no higher than so much (IWholeTool.High) leaves
    /// what it does not take to the others.
    private static int[] Shared(List<ToolWindow> on, int room, double k)
    {
        var heights = new int[on.Count];
        var rest = Enumerable.Range(0, on.Count).ToList();
        foreach (var (i, most) in rest.Select(i => (i, most: (on[i].Tool as IWholeTool)?.High * k)).Where(t => t.most is not null).ToList())
        {
            if (most >= room / rest.Count) continue;
            room -= heights[i] = (int)most!;
            rest.Remove(i);
        }
        foreach (int i in rest) heights[i] = room / rest.Count;
        return heights;
    }

    private void HideAll(Window? but = null)
    {
        foreach (var w in Members.Where(w => w != but && w.IsVisible).ToList()) w.Hide();
    }

    /// Follow the edge chosen at drop, even past a corner. The first step starts at
    /// the saved size, which may be larger than the launcher shown on this monitor.
    public void LauncherSized((int w, int h) from, (int w, int h) to, (int w, int h)? saved = null)
    {
        var basis = saved ?? from;
        foreach (var s in windows.Where(w => w.Edge == "free").Select(w => w.Spot).OfType<ToolPlace>())
        {
            if (s.Hang == "right") s.X += to.w - basis.w;
            if (s.Hang == "bottom") s.Y += to.h - basis.h;
        }
        Layout(to);
    }

    /// A tool was dropped after a drag or a resize: at the snapped distance from the launcher or an attached tool, it stays
    /// attached right there; anywhere else it floats there.
    public void Moved(ToolWindow w, Win32.RECT start)
    {
        var t = w.Rect;
        bool attach = false;
        if (L.IsShowing)
        {
            Win32.GetWindowRect(L.Handle, out var lr);
            int gap = ToolJoin.Spacing(Dpi(L.Handle) * Theme.Scale);
            attach = ToolJoin.Joined(t, lr, gap) || windows.Exists(o => o != w && o.Edge is not null && o.IsVisible && ToolJoin.Joined(t, o.Rect, gap));
        }
        // The clip belongs to the screen where the drag began, not the one under the drop.
        int? keep = null;
        if (w.Spot is { } old && w.OpenHeight is not null)
        {
            int high = start.Bottom - start.Top;
            if (attach && high == t.Bottom - t.Top) keep = old.H;
            else
            {
                var work = WorkArea((start.Left + start.Right) / 2, start.Top + 20);
                if (start.Top == work.Top && start.Bottom == work.Bottom)
                {
                    // Project both edges: their separate rounding is not a cut.
                    double k = Dpi(L.Handle) * Theme.Scale;
                    var projected = ToolJoin.Project(old, default, default, k);
                    if (projected.Bottom - projected.Top > high) w.Cut(old.H - (int)Math.Round(high / k));
                }
            }
        }
        if (attach)
        {
            Pin(w);
            if (keep is { } full) w.Spot!.H = full;
            Layout();
        }
        else if (w.Edge is not null)
        {
            Detach(w);
        }
        Save();
    }

    /// The launcher and the other tools showing, the edges a tool pulls to.
    private List<Win32.RECT> Others(ToolWindow w, bool includeLauncher = true)
    {
        var others = windows.Where(o => o != w && o.IsVisible).Select(o => o.Rect).ToList();
        if (includeLauncher && L.IsShowing)
        {
            Win32.GetWindowRect(L.Handle, out var lr);
            others.Add(lr);
        }
        return others;
    }

    /// While a tool is dragged: its edges pull (within 14 px) to the edges near it — beside another tool or the
    /// launcher, lined up with them, or against the screen's work area. The moving window previews the drop.
    public bool Magnet(ToolWindow w, ref Win32.RECT r)
    {
        double dpi = Dpi(w.Handle);
        int pull = (int)(14 * dpi), near = pull * 3;
        int gap = ToolJoin.Spacing((L.IsShowing ? Dpi(L.Handle) : dpi) * Theme.Scale);
        var others = Others(w);
        int bestX = pull + 1, bestY = pull + 1;
        void X(int edge, int to)
        {
            if (Math.Abs(to - edge) < Math.Abs(bestX)) bestX = to - edge;
        }
        void Y(int edge, int to)
        {
            if (Math.Abs(to - edge) < Math.Abs(bestY)) bestY = to - edge;
        }
        foreach (var o in others)
        {
            if (r.Top < o.Bottom + near && r.Bottom > o.Top - near)
            {
                X(r.Left, o.Right + gap);
                X(r.Right, o.Left - gap);
                X(r.Left, o.Left);
                X(r.Right, o.Right);
            }
            if (r.Left < o.Right + near && r.Right > o.Left - near)
            {
                Y(r.Top, o.Bottom + gap);
                Y(r.Bottom, o.Top - gap);
                Y(r.Top, o.Top);
                Y(r.Bottom, o.Bottom);
            }
        }
        var wa = WorkArea((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        X(r.Left, wa.Left);
        X(r.Right, wa.Right);
        Y(r.Top, wa.Top);
        Y(r.Bottom, wa.Bottom);
        bool moved = false;
        if (Math.Abs(bestX) <= pull)
        {
            r.Left += bestX;
            r.Right += bestX;
            moved = true;
        }
        if (Math.Abs(bestY) <= pull)
        {
            r.Top += bestY;
            r.Bottom += bestY;
            moved = true;
        }
        return moved;
    }

    /// While a tool is sized: the edges being pulled (WM_SIZING's WMSZ_* side) snap the same way, within 14 px, never
    /// below the window's smallest size. True: `r` changed.
    public bool MagnetEdges(ToolWindow w, int side, ref Win32.RECT r)
    {
        double dpi = Dpi(w.Handle);
        int pull = (int)(14 * dpi), near = pull * 3;
        int gap = ToolJoin.Spacing((L.IsShowing ? Dpi(L.Handle) : dpi) * Theme.Scale);
        int minW = (int)(w.MinWidth * dpi), minH = (int)(w.MinHeight * dpi);
        var rr = r;
        var others = Others(w);
        var wa = WorkArea((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        var rows = others.Where(o => rr.Top < o.Bottom + near && rr.Bottom > o.Top - near).ToList();
        var cols = others.Where(o => rr.Left < o.Right + near && rr.Right > o.Left - near).ToList();
        int Pull(int edge, IEnumerable<int> targets)
        {
            int best = 0, d = pull + 1;
            foreach (int to in targets)
                if (Math.Abs(to - edge) < d)
                {
                    d = Math.Abs(to - edge);
                    best = to - edge;
                }
            return d <= pull ? best : 0;
        }
        bool changed = false;
        if (side is 1 or 4 or 7 && Pull(rr.Left, rows.SelectMany(o => new[] { o.Right + gap, o.Left }).Append(wa.Left)) is var dl and not 0 && rr.Right - (rr.Left + dl) >= minW)
        {
            rr.Left += dl;
            changed = true;
        }
        if (side is 2 or 5 or 8 && Pull(rr.Right, rows.SelectMany(o => new[] { o.Left - gap, o.Right }).Append(wa.Right)) is var dr and not 0 && rr.Right + dr - rr.Left >= minW)
        {
            rr.Right += dr;
            changed = true;
        }
        if (side is 3 or 4 or 5 && Pull(rr.Top, cols.SelectMany(o => new[] { o.Bottom + gap, o.Top }).Append(wa.Top)) is var dt and not 0 && rr.Bottom - (rr.Top + dt) >= minH)
        {
            rr.Top += dt;
            changed = true;
        }
        if (side is 6 or 7 or 8 && Pull(rr.Bottom, cols.SelectMany(o => new[] { o.Top - gap, o.Bottom }).Append(wa.Bottom)) is var db and not 0 && rr.Bottom + db - rr.Top >= minH)
        {
            rr.Bottom += db;
            changed = true;
        }
        r = rr;
        return changed;
    }

    // ── the group with the launcher ─────────────────────────────────────────────────────────────

    /// The window is one of the attached tools, or 홈 편집's panel.
    private bool Owns(IntPtr hwnd) => hwnd != IntPtr.Zero && Members.Any(w => HandleOf(w) == hwnd);

    public bool HasFocus(IntPtr hwnd) => hwnd != IntPtr.Zero && (hwnd == L.Handle || Owns(hwnd) ||
        windows.Exists(w => w.Handle == hwnd && w.HoldsLauncher));

    /// The attached tools come back with the launcher, cloaked like it: the launcher uncloaks the returned windows with
    /// its own, once their new frame is drawn.
    public List<IntPtr> LauncherShown()
    {
        if (windows.Count == 0 && Panel is null) return [];
        var coming = Out is { } panel ? [panel] : windows.Where(w => w.Edge is not null).ToList<Window>();
        var cloaked = coming.Where(w => !w.IsVisible).Select(w => new WindowInteropHelper(w).EnsureHandle()).ToList();
        foreach (var h in cloaked) Glass.Cloak(h, true);
        Layout();
        return cloaked;
    }

    /// The opening is over: the attached tools that came back with the launcher bring what counts from now up to date
    /// ("5분 전"), which waited so that it would not hold the opening back.
    public void LauncherOpened()
    {
        foreach (var w in windows.Where(w => w.Edge is not null && w.IsVisible)) ToolUi.AgoAfterOpening(w.Tool.View);
    }

    public void LauncherHidden()
    {
        foreach (var w in Members.ToList()) w.Hide();
    }

    /// The group in front (one of it has the focus).
    public void SetTopmost(bool on)
    {
        foreach (var w in Members) w.Topmost = on;
    }

    /// Working in an attached tool keeps the group in front (the launcher stays open while the focus is in the group;
    /// its pin is left as the user set it).
    public void Activated(ToolWindow w)
    {
        if (w.Edge is not null) Entered();
    }

    /// The keyboard is in a member beside the launcher.
    public void Entered()
    {
        L.Topmost = true;
        SetTopmost(true);
        FocusMoved();
    }

    /// A member that leaves the keyboard where it is was pressed: out of another app it comes to the launcher, as Windows
    /// would leave it with no window at all.
    public void Pressed()
    {
        IntPtr fg = Win32.GetForegroundWindow();
        if (fg != L.Handle && !Owns(fg)) Unattended.Activate(L);
    }

    /// A detached tool is outside the group even when it already has the keyboard.
    public void Pressed(ToolWindow w)
    {
        if (w.Edge is null && L.IsShowing) L.GroupLeft();
    }

    /// Even a detached tool can have the focus with the launcher still up, just after detaching or dragging.
    public void Left() => L.CheckGroupFocus();

    // The launcher and its attached tools look active together. Windows draws a glass window's acrylic only while its
    // frame looks active, so a tool beside the focused launcher showed flat, and the launcher beside a focused tool. A
    // member losing the focus keeps its look (KeepLook, from its window procedure); once the focus has landed
    // (FocusMoved) every member takes the group's: active while the focus is in the group, let go together once not.
    private bool lettingGo; // the members are being told to look inactive: none keeps its look

    /// From a member's window procedure: WM_NCACTIVATE for losing the focus, with tools beside the launcher, is answered
    /// as an active one (lParam -1 as WindowChrome passes it: nothing drawn over the head); null for anything else.
    public IntPtr? KeepLook(IntPtr hwnd, int msg, IntPtr wParam)
    {
        if (msg != Win32.WM_NCACTIVATE || wParam != IntPtr.Zero || lettingGo || !(hwnd == L.Handle || Owns(hwnd))) return null;
        if (!Members.Any(w => w.IsVisible)) return null; // the launcher alone: as any window
        return Win32.DefWindowProc(hwnd, (uint)msg, new IntPtr(1), new IntPtr(-1));
    }

    /// A member gained or lost the focus: once it has landed, the members look as the group is, active or not.
    public void FocusMoved() => L.Dispatcher.BeginInvoke(() =>
    {
        IntPtr fg = Win32.GetForegroundWindow();
        bool active = L.IsShowing && (fg == L.Handle || Owns(fg));
        var others = Members.Select(HandleOf).Append(L.Handle).Where(h => h != IntPtr.Zero && h != fg).ToList();
        lettingGo = !active;
        try
        {
            foreach (var h in others) Win32.SendMessage(h, (uint)Win32.WM_NCACTIVATE, new IntPtr(active ? 1 : 0), IntPtr.Zero);
        }
        finally
        {
            lettingGo = false;
        }
    }, DispatcherPriority.Input);

    /// Esc in a tool: an attached one hides with the launcher; a floating one keeps it (true: handled).
    public bool Escape(ToolWindow w)
    {
        if (w.Edge is null) return false;
        L.Dismiss();
        return true;
    }

    // ── kept across starts ──────────────────────────────────────────────────────────────────────

    public void Save()
    {
        Settings.Current.Tools = windows.Select(w =>
        {
            var s = w.Edge == "free" ? w.Spot : null;
            var r = w.Edge is null && w.Handle != IntPtr.Zero ? w.Rect : w.BeforeClamp;
            return new ToolPlace
            {
                Key = w.Tool.Key,
                Edge = w.Edge,
                Hang = s?.Hang,
                OnTop = w.OnTop,
                Note = w.Tool.State,
                X = s?.X ?? r.Left,
                Y = s?.Y ?? r.Top,
                W = s?.W ?? r.Right - r.Left,
                H = s?.H ?? r.Bottom - r.Top,
                Grown = w.Grown,
            };
        }).ToList();
        Settings.Save();
    }

    /// At start: the tools left open come back (floating ones now, attached ones with the launcher).
    public void Restore()
    {
        var settings = Settings.Current;
        var places = settings.Tools.Where(p => Kinds.Any(k => k.key == p.Key)).GroupBy(p => p.Key).Select(g => g.First()).ToList();
        bool repaired = places.Exists(p => p.Edge == "free" && p.Hang is null) &&
            ToolJoin.Restore(places, settings.Width, settings.Height, Theme.Scale, L.ShownToolLayoutSize());
        foreach (var p in places)
        {
            bool spot = p.Edge == "free" && p.W > 0 && p.H > 0;
            var w = new ToolWindow(this, Make(p.Key, p.Note), p.Edge == "free" && !spot ? "right" : p.Edge, p.OnTop);
            if (p.Grown is null)
            {
                p.Grown = OldGrowth(w, p);
                repaired = true;
            }
            w.Grown = w.OpenHeight is not null && (spot || p.Edge is null) ? Math.Max(0, p.Grown.Value) : 0;
            if (spot) w.Spot = new ToolPlace { Hang = p.Hang, X = p.X, Y = p.Y, W = p.W, H = p.H };
            windows.Add(w);
            if (p.Edge is null) Float(w, p, restore: true);
        }
        if (repaired) Settings.Save();
    }

    // Old records contain only the open height. Attached heights are already in dip;
    // floating rectangles use pixels on the monitor that held the saved window.
    private static int OldGrowth(ToolWindow w, ToolPlace p)
    {
        if (w.OpenHeight is not { } open || w.Edge is not (null or "free")) return 0;
        double k = 1;
        if (w.Edge is null)
        {
            var box = new Win32.RECT { Left = p.X, Top = p.Y, Right = p.X + p.W, Bottom = p.Y + p.H };
            k = (OnMonitor.Area(Win32.MonitorFromRect(ref box, Win32.MONITOR_DEFAULTTONEAREST))?.Dpi ?? 1) * Theme.Scale;
        }
        return Math.Abs(p.H - Math.Round(open * k)) <= 1 ? Math.Max(0, (int)Math.Round(open - w.Opens.Height)) : 0;
    }

    // ── screens ─────────────────────────────────────────────────────────────────────────────────

    /// A window's screen scale (1 = 96 dpi).
    public static double Dpi(IntPtr hwnd) => hwnd != IntPtr.Zero && Win32.GetDpiForWindow(hwnd) is > 0 and var d ? d / 96.0 : 1;

    private Win32.RECT WorkArea(int x, int y)
    {
        if (ScreensForQa is { } screens)
            return screens.FirstOrDefault(s => Inside(s, x, y), screens[0]);
        var mon = Win32.MonitorFromPoint(new Win32.POINT { X = x, Y = y }, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        return Win32.GetMonitorInfo(mon, ref info) ? info.rcWork : new Win32.RECT { Right = 1920, Bottom = 1080 };
    }

    private static bool Inside(Win32.RECT r, int x, int y) => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;

    private bool OnScreen(int x, int y) => ScreensForQa is { } screens ? screens.Any(s => Inside(s, x, y))
        : Win32.MonitorFromPoint(new Win32.POINT { X = x, Y = y }, 0 /* MONITOR_DEFAULTTONULL */) != IntPtr.Zero;

    /// A monitor may be gone, or neither side of the launcher may have room. Move just this showing,
    /// not the offset it remembers. A tool on a neighbouring monitor stays on that monitor.
    private void PlaceTool(ToolWindow tool, int x, int y, int width, int height, Win32.RECT? launcherWork = null)
    {
        tool.BeforeClamp = new Win32.RECT { Left = x, Top = y, Right = x + width, Bottom = y + height };
        if (ScreensForQa is not null || !OnMonitor.Offstage(x))
        {
            int middle = x + width / 2, title = y + 20;
            var work = launcherWork is { } own && Inside(own, middle, title) ? own : WorkArea(middle, title);
            var fit = OnMonitor.Within(work, x, y, width, height);
            if (!Inside(work, middle, title)) (x, y) = (fit.x, fit.y);
            if (tool.OpenHeight is not null && !Covers(tool, x, y, width, height, fit.y, fit.height))
                (y, height) = (fit.y, fit.height);
        }
        tool.PlaceAt(x, y, width, height);
    }
}
