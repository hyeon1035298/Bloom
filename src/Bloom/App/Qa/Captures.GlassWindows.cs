using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-glass <png>` with BLOOM_QA_GLASS_WINDOWS=1: the real glass windows over the busy backdrop on the given
/// monitor, never activated (each is made unactivatable first), in each style and theme: the launcher, 설정, AI 채팅,
/// a document window and a notice, screen-grabbed with room for the glass's shadow (each window's rectangle written
/// down), and what a click at their corner, shadow and middle reaches (WindowFromPoint). Then the document, settings and
/// AI chat windows maximized in the default style; in 글래스: the glass's window following moves and sizes (its rectangle
/// against the one expected, at once), held inside the work area when the window fills the left half, square without a
/// reach when maximized; the style switched while the windows are open and back (the default style's grab before and
/// after); and the launcher at 크기 125 % and 150 %. Everything goes to <png>-windows.txt beside the grabs.
internal static partial class Captures
{
    private const int GrabRoom = 140; // px round a window in its grab, further than a shadow reaches

    private static async Task GlassWindows(Host host, string file, int display, Window backdrop, Win32.RECT monitor, Win32.RECT work)
    {
        var log = new StringBuilder();
        var s = Settings.Current;
        IntPtr back = new WindowInteropHelper(backdrop).Handle;
        IntPtr was = Win32.GetForegroundWindow();
        var w = host.Window;
        w.ShowActivated = false;
        var t = LogThread("qa-glass");
        host.Chats.Threads.Insert(0, t);
        var link = MadeUpT3(host);
        string Out(string name) => file.Replace(".png", $"-{name}.png");
        try
        {
            foreach (string style in DrawnStyles)
                foreach (string theme in new[] { "dark", "light" })
                {
                    SettingEffects.UiStyle(style);
                    Theme.Apply(theme);
                    string p = $"{style}-{theme}";
                    Log.Write($"qa-glass windows: {p}");
                    // the launcher
                    w.Go(Mode.Root, "메모");
                    w.Place(display);
                    w.Show();
                    Quiet(w.Handle);
                    await Task.Delay(900);
                    Grab(w.Handle, Out($"launcher-{p}"), monitor);
                    Placed(log, $"{p} launcher", w.Handle);
                    Probe(log, p, "launcher", w.Handle, back, WindowProbes(w.Handle));
                    w.Hide();
                    // 설정, AI 채팅
                    foreach (var (name, make) in new (string, Func<Window>)[] { ("settings", () => new SettingsWindow(host)), ("chat", () => new ChatWindow(host, t)) })
                    {
                        Log.Write($"qa-glass windows: {p} {name}");
                        var win = await Open(make, backdrop, monitor);
                        if (win is SettingsWindow sw) sw.Page("general");
                        await Task.Delay(700);
                        IntPtr h = new WindowInteropHelper(win).Handle;
                        Grab(h, Out($"{name}-{p}"), monitor);
                        Placed(log, $"{p} {name}", h);
                        Probe(log, p, name, h, back, WindowProbes(h));
                        Under(log, $"{p} {name}", h);
                        win.Close();
                    }
                    // a document window (a glass frame, as the tool windows)
                    var doc = await Doc(file, backdrop);
                    IntPtr dh = doc.Handle;
                    Grab(dh, Out($"doc-{p}"), monitor);
                    Placed(log, $"{p} doc", dh);
                    Probe(log, p, "doc", dh, back, WindowProbes(dh));
                    Under(log, $"{p} doc", dh);
                    doc.Close();
                    // a notice
                    var nw = new NoticeWindow { PinnedForQa = new Point(backdrop.Left + 900, backdrop.Top + 400), Topmost = true };
                    nw.Add(SampleDone("Codex", Tr("결제 모듈 테스트 추가", "Add payment module tests"), 12));
                    await Task.Delay(800);
                    Grab(new WindowInteropHelper(nw).Handle, Out($"notice-{p}"), monitor);
                    nw.Close();
                }
            Log.Write("qa-glass windows: default maximized");
            await DefaultMaximized(host, log, file, backdrop, monitor, work, Out);
            Log.Write("qa-glass windows: follow");
            await Follows(host, log, backdrop, monitor, work);
            Log.Write("qa-glass windows: switch");
            await Switches(host, log, backdrop, monitor, display, Out);
            Log.Write("qa-glass windows: scales");
            await Scales(host, log, back, monitor, work, display, Out);
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            SettingEffects.UiStyle(UiStyle.DefaultKey);
            host.Chats.Threads.Remove(t);
            RealT3(host, link);
            log.AppendLine($"foreground kept: {Win32.GetForegroundWindow() == was}");
            await File.WriteAllTextAsync(file.Replace(".png", "-windows.txt"), log.ToString());
        }
    }

    /// A document window over the backdrop, never activated, at the backdrop's top-left plus a step (it opens off the
    /// screen, unactivated, and is moved there).
    private static async Task<DocWindow> Doc(string file, Window backdrop)
    {
        string md = Path.Combine(Path.GetDirectoryName(file) ?? ".", "qa-glass-doc.md");
        await File.WriteAllTextAsync(md, "# Glass window\n\nWhether dim and faint words read on the glass.\n");
        DocWindow.OffScreenForQa = true;
        var doc = DocWindow.Show(md);
        DocWindow.OffScreenForQa = false;
        IntPtr h = doc.Handle;
        Quiet(h);
        var at = backdrop.PointToScreen(new Point(360, 200));
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, (int)at.X, (int)at.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        await Task.Delay(700);
        return doc;
    }

    /// The default style: a document, settings and AI chat window maximized, each one's glass's window and region the
    /// work area (no reach, no corner), grabbed.
    private static async Task DefaultMaximized(Host host, StringBuilder log, string file, Window backdrop, Win32.RECT monitor, Win32.RECT work, Func<string, string> named)
    {
        SettingEffects.UiStyle(UiStyle.DefaultKey);
        Theme.Apply("dark");
        foreach (var (name, make) in new (string, Func<Task<Window>>)[]
        {
            ("doc", async () => await Doc(file, backdrop)),
            ("settings", () => Open(() => new SettingsWindow(host), backdrop, monitor)),
            ("chat", () => Open(() => new ChatWindow(host, host.Chats.Threads[0]), backdrop, monitor)),
        })
        {
            var win = await make();
            IntPtr h = new WindowInteropHelper(win).Handle;
            // as the window's own button does it: Win32.ShowWindow does no maximize in an unattended run, while WPF's
            // still maximizes and Unattended's hook keeps the window from being activated
            win.WindowState = WindowState.Maximized;
            await Task.Delay(700);
            Grab(h, named($"{name}-maximized-default-dark"), monitor);
            var u = Under(log, $"default dark {name} maximized", h);
            Win32.GetWindowRect(h, out var mr);
            bool cut = GetWindowRgnBox(h, out var box) != 0 && box.Left + mr.Left == work.Left && box.Top + mr.Top == work.Top && box.Right + mr.Left == work.Right && box.Bottom + mr.Top == work.Bottom;
            log.AppendLine($"default maximized {name}: glass's window = work area {u is { } m && m.Left == work.Left && m.Top == work.Top && m.Right == work.Right && m.Bottom == work.Bottom}, region = work area {cut}");
            win.Close();
        }
    }

    /// A window's rectangle on the screen, written down (where it lies in its grab: GrabRoom round it, inside the monitor).
    private static void Placed(StringBuilder log, string what, IntPtr h)
    {
        if (Win32.GetWindowRect(h, out var r)) log.AppendLine($"{what} at {r.Left},{r.Top},{r.Right},{r.Bottom}");
    }

    /// 글래스: the glass's window against the rectangle it should have, right after each move and size, then snapped to
    /// the left half and maximized.
    private static async Task Follows(Host host, StringBuilder log, Window backdrop, Win32.RECT monitor, Win32.RECT work)
    {
        SettingEffects.UiStyle(UiStyle.GlassKey);
        Theme.Apply("dark");
        var win = await Open(() => new SettingsWindow(host), backdrop, monitor);
        IntPtr h = new WindowInteropHelper(win).Handle;
        await Task.Delay(500);
        int bad = 0, steps = 0;
        Win32.GetWindowRect(h, out var r0);
        for (int i = 1; i <= 12; i++)
        {
            int dx = i * 23, grow = i % 3 * 17;
            Win32.SetWindowPos(h, IntPtr.Zero, r0.Left + dx, r0.Top + dx / 2, r0.Right - r0.Left + grow, r0.Bottom - r0.Top + grow, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            steps++;
            if (!Matches(h, work)) bad++;
            await Task.Delay(16);
        }
        log.AppendLine($"follow: {steps} moves and sizes, the glass's window off the expected rectangle after {bad}");
        Grab(h, file: null, monitor);
        // the left half, as snapping leaves it: nothing past the work area
        Win32.SetWindowPos(h, IntPtr.Zero, work.Left, work.Top, (work.Right - work.Left) / 2, work.Bottom - work.Top, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        await Task.Delay(400);
        var u = Under(log, "glass dark settings left-half", h);
        log.AppendLine($"left half: glass's window inside the work area {u is { } a && a.Left >= work.Left && a.Top >= work.Top && a.Bottom <= work.Bottom}");
        win.WindowState = WindowState.Maximized; // as DefaultMaximized does
        await Task.Delay(600);
        u = Under(log, "glass dark settings maximized", h);
        Win32.GetWindowRect(h, out var mr);
        bool cut = GetWindowRgnBox(h, out var box) != 0 && box.Left + mr.Left == work.Left && box.Top + mr.Top == work.Top && box.Right + mr.Left == work.Right && box.Bottom + mr.Top == work.Bottom;
        log.AppendLine($"maximized: glass's window = work area {u is { } m && m.Left == work.Left && m.Top == work.Top && m.Right == work.Right && m.Bottom == work.Bottom}, region = work area {cut}");
        win.Close();
    }

    /// The style switched while the windows are open, and back: the default style's grabs before and after. In each
    /// style the window buttons' hit test on the glass (the maximize one HTMAXBUTTON, beside them the drag band's
    /// HTCAPTION).
    private static async Task Switches(Host host, StringBuilder log, Window backdrop, Win32.RECT monitor, int display, Func<string, string> named)
    {
        SettingEffects.UiStyle(UiStyle.DefaultKey);
        SettingEffects.Theme("dark");
        var sw = (SettingsWindow)await Open(() => new SettingsWindow(host), backdrop, monitor);
        IntPtr h = new WindowInteropHelper(sw).Handle;
        sw.Page("general");
        var cw = (ChatWindow)await Open(() => new ChatWindow(host, host.Chats.Threads[0]), backdrop, monitor);
        cw.Left = backdrop.Left + 1400;
        IntPtr c = new WindowInteropHelper(cw).Handle;
        var l = host.Window;
        l.Go(Mode.Root, "메모");
        l.Place(display);
        l.Show();
        await Task.Delay(900);
        (byte[]? Settings, byte[]? Chat, byte[]? Launcher) Grabs(string step) =>
            (Grab(h, named($"switch-settings-{step}"), monitor), Grab(c, named($"switch-chat-{step}"), monitor), Grab(l.Handle, named($"switch-launcher-{step}"), monitor));
        var before = Grabs("before");
        Probe(log, "switch default settings", sw.ChromeForQa, h);
        Probe(log, "switch default chat", cw.ChromeForQa, c);
        SettingEffects.UiStyle(UiStyle.GlassKey);
        await Task.Delay(900);
        Grabs("glass");
        int unders = UnderWindows();
        var glassRegion = (GetWindowRgnBox(h, out _) != 0, GetWindowRgnBox(c, out _) != 0);
        Probe(log, "switch glass settings", sw.ChromeForQa, h);
        Probe(log, "switch glass chat", cw.ChromeForQa, c);
        SettingEffects.UiStyle(UiStyle.DefaultKey);
        await Task.Delay(900);
        var after = Grabs("after");
        Probe(log, "switch default again settings", sw.ChromeForQa, h);
        Probe(log, "switch default again chat", cw.ChromeForQa, c);
        string Diff(byte[]? a, byte[]? b) => $"{Differ(a, b)} px ({Differ(a, b, Faint)} by more than {Faint} levels)";
        log.AppendLine($"switch: in 글래스 {unders} glass windows of Bloom's, settings cut {glassRegion.Item1}, chat cut {glassRegion.Item2}; back in the default style the settings grab differs in {Diff(before.Settings, after.Settings)}, the chat's in {Diff(before.Chat, after.Chat)}, the launcher's in {Diff(before.Launcher, after.Launcher)}; cut after: settings {GetWindowRgnBox(h, out _) != 0}, chat {GetWindowRgnBox(c, out _) != 0}");
        l.Hide();
        cw.Close();
        sw.Close();
    }

    /// The launcher in 글래스 at 크기 125 % and 150 %: grabs and the click test at its corner and shadow. With 설정 open in
    /// the work area's bottom-right corner first: grown with the scale, still inside the work area.
    private static async Task Scales(Host host, StringBuilder log, IntPtr back, Win32.RECT monitor, Win32.RECT work, int display, Func<string, string> named)
    {
        SettingEffects.UiStyle(UiStyle.GlassKey);
        Theme.Apply("dark");
        var l = host.Window;
        double was = Theme.Scale;
        foreach (double scale in new[] { 1.25, 1.5 })
        {
            Theme.SetScale(scale);
            l.Go(Mode.Root, "메모");
            l.Place(display);
            l.Show();
            await Task.Delay(900);
            Grab(l.Handle, named($"launcher-scale{scale * 100:0}"), monitor);
            Probe(log, $"scale {scale * 100:0}%", "launcher", l.Handle, back, WindowProbes(l.Handle));
            l.Hide();
        }
        Theme.SetScale(was);
        var corner = await Open(() => new SettingsWindow(host), host.Window, monitor);
        IntPtr ch = new WindowInteropHelper(corner).Handle;
        Win32.GetWindowRect(ch, out var c0);
        Win32.SetWindowPos(ch, IntPtr.Zero, work.Right - (c0.Right - c0.Left) - 8, work.Bottom - (c0.Bottom - c0.Top) - 8, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        await Task.Delay(300);
        Theme.SetScale(1.5);
        await Task.Delay(500);
        Win32.GetWindowRect(ch, out var c);
        log.AppendLine($"scale 150% settings from the bottom-right corner: {c.Left},{c.Top},{c.Right},{c.Bottom} inside the work area {c.Left >= work.Left && c.Top >= work.Top && c.Right <= work.Right && c.Bottom <= work.Bottom}");
        corner.Close();
        Theme.SetScale(was);
    }

    /// A window shown over the backdrop, never activated, at the backdrop's top-left plus a step.
    private static async Task<Window> Open(Func<Window> make, Window backdrop, Win32.RECT monitor)
    {
        var win = make();
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Left = backdrop.Left + 360;
        win.Top = backdrop.Top + 200;
        win.ShowActivated = false;
        win.Topmost = true;
        win.SourceInitialized += (_, _) => Quiet(new WindowInteropHelper(win).Handle);
        win.Show();
        await Task.Delay(300);
        return win;
    }

    /// The window can't be activated, by a click or by being shown or maximized.
    private static void Quiet(IntPtr h)
    {
        long ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(ex | Win32.WS_EX_NOACTIVATE));
    }

    /// The window's grab with room round it (inside the monitor), saved as `file` when given; its pixels.
    private static byte[]? Grab(IntPtr h, string? file, Win32.RECT monitor)
    {
        if (RoomRound(h, monitor) is not { } rect) return null;
        _ = Win32.DwmFlush();
        if (ScreenGrab.Grab(rect) is not { } px) return null;
        if (file is not null) SaveGrab(rect, px, file);
        return px;
    }

    /// The window's rectangle on the screen with GrabRoom round it, inside the monitor.
    private static ScreenRect? RoomRound(IntPtr h, Win32.RECT monitor)
    {
        if (!Win32.GetWindowRect(h, out var r)) return null;
        int l = Math.Max(monitor.Left, r.Left - GrabRoom), t = Math.Max(monitor.Top, r.Top - GrabRoom);
        int rr = Math.Min(monitor.Right, r.Right + GrabRoom), b = Math.Min(monitor.Bottom, r.Bottom + GrabRoom);
        return new ScreenRect(l, t, rr - l, b - t);
    }

    private static void SaveGrab(ScreenRect rect, byte[] px, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(rect.Width, rect.Height, 96, 96, PixelFormats.Bgra32, null, px, rect.Width * 4)));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    /// The levels a channel may move by and still count as the same pixel in the switch's before and after: text
    /// drawn again over the glass lands up to 16 off on the glyphs' edges.
    private const int Faint = 16;

    /// Pixels where `a` and `b` differ by more than `over` levels in a channel.
    private static int Differ(byte[]? a, byte[]? b, int over = 0)
    {
        if (a is null || b is null || a.Length != b.Length) return -1;
        int n = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) > over || Math.Abs(a[i + 1] - b[i + 1]) > over || Math.Abs(a[i + 2] - b[i + 2]) > over) n++;
        return n;
    }

    /// A window's probes: 2 px inside its top-left corner, 30 px under it (its shadow), its middle.
    private static (string, int, int)[] WindowProbes(IntPtr h)
    {
        if (!Win32.GetWindowRect(h, out var r)) return [];
        int cx = (r.Left + r.Right) / 2;
        return [("corner", r.Left + 2, r.Top + 2), ("shadow", cx, r.Bottom + 30), ("middle", cx, (r.Top + r.Bottom) / 2)];
    }

    private static void Probe(StringBuilder log, string p, string name, IntPtr h, IntPtr back, (string, int, int)[] probes)
    {
        foreach (var (at, x, y) in probes)
        {
            IntPtr hit = WindowFromPoint(new Win32.POINT { X = x, Y = y });
            var cls = new StringBuilder(64);
            _ = Win32.GetClassName(hit, cls, 64);
            string who = hit == h ? "the window" : hit == back ? "backdrop" : cls.ToString();
            log.AppendLine($"{p} {name} {at} ({x},{y}): {who}");
        }
    }

    /// The glass's window right under `h` (OwnGlass places it there), written down; its rectangle.
    private static Win32.RECT? Under(StringBuilder log, string what, IntPtr h)
    {
        Win32.GetWindowRect(h, out var r);
        IntPtr below = Win32.GetWindow(h, 2 /* GW_HWNDNEXT */);
        var cls = new StringBuilder(64);
        _ = Win32.GetClassName(below, cls, 64);
        bool glass = cls.ToString() == "Bloom.GlassUnder" && Win32.IsWindowVisible(below);
        Win32.RECT? u = glass && Win32.GetWindowRect(below, out var ur) ? ur : null;
        log.AppendLine($"{what}: window {r.Left},{r.Top},{r.Right},{r.Bottom} · glass's window {(u is { } a ? $"{a.Left},{a.Top},{a.Right},{a.Bottom}" : "none")}");
        return u;
    }

    /// The glass's window is where 글래스 puts it for the window `h` now (ShadowReach.Around its rectangle).
    private static bool Matches(IntPtr h, Win32.RECT work)
    {
        Win32.GetWindowRect(h, out var r);
        IntPtr below = Win32.GetWindow(h, 2 /* GW_HWNDNEXT */);
        if (!Win32.GetWindowRect(below, out var u)) return false;
        var want = ShadowReach.Around(r, ShadowReach.Of(WindowGlass.Scale(h)), work);
        return u.Left == want.Left && u.Top == want.Top && u.Right == want.Right && u.Bottom == want.Bottom;
    }

    /// Bloom's glass windows on screen.
    private static int UnderWindows()
    {
        int n = 0;
        uint me = (uint)Environment.ProcessId;
        Win32.EnumWindows((hwnd, _) =>
        {
            var cls = new StringBuilder(64);
            _ = Win32.GetClassName(hwnd, cls, 64);
            if (cls.ToString() == "Bloom.GlassUnder" && Win32.IsWindowVisible(hwnd) && Win32.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == me) n++;
            return true;
        }, IntPtr.Zero);
        return n;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowRgnBox(IntPtr hwnd, out Win32.RECT rect);
}
