using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-chrome <dir> [--display=N]`: the settings and AI chat windows as real windows on that monitor (2 by default;
/// on top, never activated), each grabbed as Windows composes it (PrintWindow: the window alone, never what is on the
/// screen round or over it, so no other program's content): the default style, then 글래스 switched to while they are
/// open (dark, light; the maximize button's click as Windows sends it, counted and not carried out), then the default
/// again. chrome.txt has Windows' hit test at the window buttons (the maximize one HTMAXBUTTON) and which window
/// WindowFromPoint finds there, a document window's maximize button, and whether the default came back pixel for pixel.
/// Messages go to this run's windows only.
internal static partial class Captures
{
    public static async Task Chrome(Host host, string dir, int display)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        var s = Settings.Current;
        string wasStyle = s.UiStyle, wasTheme = s.Theme;
        var t = LogThread("qa-chrome");
        t.Created = t.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        host.Chats.Threads.Insert(0, t);
        var link = MadeUpT3(host); // the chat window's T3 section: made-up threads, never this PC's
        SettingsWindow? sw = null;
        ChatWindow? cw = null;
        Window? backdrop = null;
        try
        {
            var mons = Launcher.Monitors();
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            Win32.GetMonitorInfo(mons[Math.Clamp(display - 1, 0, mons.Count - 1)], ref info);
            var work = info.rcWork;
            log.AppendLine($"monitor {display}: {info.rcMonitor.Left},{info.rcMonitor.Top},{info.rcMonitor.Right},{info.rcMonitor.Bottom} · work {work.Left},{work.Top},{work.Right},{work.Bottom}");

            s.UiStyle = UiStyle.DefaultKey;
            Theme.Apply("dark");
            sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Topmost = true };
            cw = new ChatWindow(host, t) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Topmost = true };
            // never in front: the windows put the keyboard in their fields as they load, which activates a window; the
            // user's typing must stay in the user's window (no foreground change from this process, no activation)
            bool locked = LockSetForegroundWindow(LSFW_LOCK);
            NoActivate(sw);
            NoActivate(cw);
            // a plain ground of this run's own under both, so a frame picture shows nothing of the user's screen
            backdrop = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Topmost = true,
                ShowActivated = false,
                Left = -32000,
                Top = -32000,
                Width = 10,
                Height = 10,
                Background = new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x4E, 0x8C), System.Windows.Media.Color.FromRgb(0xC8, 0x86, 0x6A), 20),
            };
            NoActivate(backdrop);
            backdrop.Show();
            sw.Show();
            cw.Show();
            IntPtr sh = Handle(sw), ch = Handle(cw);
            Win32.GetWindowRect(sh, out var sr);
            Win32.GetWindowRect(ch, out var cr);
            Win32.SetWindowPos(Handle(backdrop), IntPtr.Zero, work.Left, work.Top, (sr.Right - sr.Left) + (cr.Right - cr.Left) + 140, Math.Max(sr.Bottom - sr.Top, cr.Bottom - cr.Top) + 80, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            Win32.SetWindowPos(sh, IntPtr.Zero, work.Left + 40, work.Top + 40, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            Win32.SetWindowPos(ch, IntPtr.Zero, work.Left + 40 + (sr.Right - sr.Left) + 60, work.Top + 40, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            await Task.Delay(900);
            log.AppendLine($"shown: in front {Front(sh, ch)} · settings active {sw.IsActive}, chat active {cw.IsActive} · foreground changes locked {locked}");
            var before = new Dictionary<string, BitmapSource>
            {
                ["settings"] = GrabWindow(sh, dir, "1-default-dark-settings"),
                ["chat"] = GrabWindow(ch, dir, "1-default-dark-chat"),
            };
            Probe(log, "default settings", sw.ChromeForQa, sh);
            Probe(log, "default chat", cw.ChromeForQa, ch);

            // 글래스, switched to while both are open (설정 > 일반 > 모양 > 스타일's own path)
            SettingEffects.UiStyle(UiStyle.GlassKey);
            Theme.Apply("dark"); // the switch paints the settings' own theme (system)
            await Task.Delay(900);
            Probe(log, "glass settings", sw.ChromeForQa, sh);
            Probe(log, "glass chat", cw.ChromeForQa, ch);
            GrabWindow(sh, dir, "2-glass-dark-settings");
            Framed(log, sh, dir, "2-glass-dark-settings-frame");
            Framed(log, ch, dir, "2-glass-dark-chat-frame");
            GrabWindow(ch, dir, "2-glass-dark-chat");

            Theme.Apply("light");
            await Task.Delay(700);
            GrabWindow(sh, dir, "3-glass-light-settings");
            GrabWindow(ch, dir, "3-glass-light-chat");
            Framed(log, sh, dir, "3-glass-light-settings-frame");
            Probe(log, "glass light settings", sw.ChromeForQa, sh);

            // a click on the maximize button as Windows sends it over HTMAXBUTTON (counted, not carried out: maximizing
            // would bring the window in front), and a press on it let go over the close button, which is no click
            int clicks = 0;
            sw.ChromeForQa.Snap.ClickForQa = () => clicks++;
            var middle = sw.ChromeForQa.Snap.MiddleForQa()!.Value;
            var closeAt = sw.ChromeForQa.Buttons.Close.PointToScreen(new Point(6, 6));
            Press(sh, middle, Win32.HTMAXBUTTON, Win32.WM_NCLBUTTONDOWN);
            Press(sh, middle, Win32.HTMAXBUTTON, Win32.WM_NCLBUTTONUP);
            int once = clicks;
            Press(sh, middle, Win32.HTMAXBUTTON, Win32.WM_NCLBUTTONDOWN);
            Press(sh, closeAt, 1 /* HTCLIENT */, Win32.WM_NCLBUTTONUP);
            sw.ChromeForQa.Snap.ClickForQa = null;
            log.AppendLine($"maximize button: press and release on it → {once} click · press on it, release elsewhere → {clicks - once} more · state {sw.WindowState}");

            // the default again, while open: the same pixels as before
            SettingEffects.UiStyle(UiStyle.DefaultKey);
            Theme.Apply("dark");
            await Task.Delay(900);
            foreach (var (name, hwnd) in new[] { ("settings", sh), ("chat", ch) })
            {
                var after = GrabWindow(hwnd, dir, $"4-default-dark-{name}-again");
                log.AppendLine($"default again, {name}: {Differ(before[name], after)} · inside Windows' frame: {Differ(Client(before[name], hwnd), Client(after, hwnd))}");
            }
            log.AppendLine($"at the end: in front {Front(sh, ch)} · settings active {sw.IsActive}, chat active {cw.IsActive}");

            await StyleSwitchKeepsState(host, t, log, work);

            // a document window's maximize button, through the same hit test (off-screen, never shown)
            string md = Path.Combine(dir, "chrome-doc.md");
            File.WriteAllText(md, "# chrome\n");
            DocWindow.OffScreenForQa = true;
            var doc = DocWindow.Show(md);
            await Task.Delay(500);
            log.AppendLine($"document window: hit test on its maximize button {doc.MaxHitForQa()} (HTMAXBUTTON = {Win32.HTMAXBUTTON})");
            doc.Close();
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        finally
        {
            LockSetForegroundWindow(LSFW_UNLOCK);
            cw?.Close();
            backdrop?.Close();
            sw?.Close();
            s.UiStyle = wasStyle;
            Settings.Save();
            host.Chats.Threads.Remove(t);
            RealT3(host, link);
            Theme.Apply(wasTheme);
            UiStyle.RaiseChanged();
        }
        File.WriteAllText(Path.Combine(dir, "chrome.txt"), log.ToString());
        host.Quit();
    }

    private static IntPtr Handle(Window w) => new WindowInteropHelper(w).Handle;

    /// The settings and AI chat windows opened with 글래스 already on (their style read before they are shown), then the
    /// default: both stay shown. Then the chat window minimized in the default, 글래스, restored there, the default again:
    /// Windows calls it minimized only if it is. Each line: shown, and the style's WS_MAXIMIZE and WS_MINIMIZE against
    /// IsZoomed and IsIconic, which must agree.
    private static async Task StyleSwitchKeepsState(Host host, Bloom.Ai.ChatThread t, StringBuilder log, Win32.RECT work)
    {
        SettingsWindow? sw = null;
        ChatWindow? cw = null;
        try
        {
            SettingEffects.UiStyle(UiStyle.GlassKey);
            Theme.Apply("dark");
            await Task.Delay(500);
            sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Topmost = true };
            cw = new ChatWindow(host, t) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Topmost = true };
            NoActivate(sw);
            NoActivate(cw);
            sw.Show();
            cw.Show();
            IntPtr sh = Handle(sw), ch = Handle(cw);
            Win32.SetWindowPos(sh, IntPtr.Zero, work.Left + 40, work.Top + 40, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            Win32.SetWindowPos(ch, IntPtr.Zero, work.Left + 120, work.Top + 120, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            await Task.Delay(600);
            string settingsWas = State(sh), chatWas = State(ch);
            log.AppendLine($"opened in 글래스: settings {settingsWas} · chat {chatWas}");
            SettingEffects.UiStyle(UiStyle.DefaultKey);
            Theme.Apply("dark");
            await Task.Delay(600);
            log.AppendLine($"opened in 글래스, then the default: settings {State(sh)} {Kept(settingsWas, State(sh))} · chat {State(ch)} {Kept(chatWas, State(ch))}");

            // minimized and restored without activation (maximizing would activate it): the same stale style bit as a
            // window maximized before the switch and restored after it
            Win32.ShowWindow(ch, SW_SHOWMINNOACTIVE);
            await Task.Delay(400);
            log.AppendLine($"chat minimized in the default: {State(ch)}");
            SettingEffects.UiStyle(UiStyle.GlassKey);
            Theme.Apply("dark");
            await Task.Delay(500);
            Win32.ShowWindow(ch, SW_SHOWNOACTIVATE);
            await Task.Delay(400);
            chatWas = State(ch);
            log.AppendLine($"chat restored in 글래스: {chatWas}");
            SettingEffects.UiStyle(UiStyle.DefaultKey);
            Theme.Apply("dark");
            await Task.Delay(500);
            log.AppendLine($"then the default: chat {State(ch)} {Kept(chatWas, State(ch))}");
        }
        finally
        {
            cw?.Close();
            sw?.Close();
        }
    }

    /// A style switch leaves the window as it was (shown, maximized, minimized).
    private static string Kept(string was, string now) => was == now ? "[kept]" : "[CHANGED by the switch]";

    /// Whether the window is shown, and whether its style's maximized and minimized bits agree with Windows' own
    /// answer (a stale bit: Windows' maximize button, caption double-click and snapping work from the wrong state).
    private static string State(IntPtr hwnd)
    {
        long style = Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        bool max = (style & WS_MAXIMIZE) != 0, min = (style & WS_MINIMIZE) != 0, zoomed = IsZoomed(hwnd), iconic = IsIconic(hwnd);
        string agree = max == zoomed && min == iconic ? "agree" : "DISAGREE";
        return $"shown {Win32.IsWindowVisible(hwnd)}, WS_MAXIMIZE {max} IsZoomed {zoomed}, WS_MINIMIZE {min} IsIconic {iconic} ({agree})";
    }

    /// The window made one that is never activated (WS_EX_NOACTIVATE), from its first message on.
    private static void NoActivate(Window w) => w.SourceInitialized += (_, _) =>
    {
        IntPtr h = Handle(w);
        Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64() | Win32.WS_EX_NOACTIVATE));
    };

    /// Which of this run's windows is the foreground window (none: the user's window stays in front).
    private static string Front(IntPtr settings, IntPtr chat)
    {
        IntPtr f = Win32.GetForegroundWindow();
        return f == settings ? "settings" : f == chat ? "chat" : "none of this run's";
    }

    /// A window's picture without Windows' frame round its client area (the title bar draws in front or behind by
    /// activation, which this run never changes on purpose).
    private static BitmapSource Client(BitmapSource window, IntPtr hwnd)
    {
        Win32.GetWindowRect(hwnd, out var r);
        GetClientRect(hwnd, out var c);
        var origin = new Win32.POINT();
        ClientToScreen(hwnd, ref origin);
        return new CroppedBitmap(window, new Int32Rect(origin.X - r.Left, origin.Y - r.Top, c.Right, c.Bottom));
    }

    /// Windows' hit test at each window button, and that the maximize button's point is this window's on the screen.
    private static void Probe(StringBuilder log, string label, WindowCaption chrome, IntPtr hwnd)
    {
        FrameworkElement group = chrome.Buttons;
        FrameworkElement close = chrome.Buttons.Close, minimize = chrome.Buttons.Minimize;
        string At(FrameworkElement b)
        {
            var p = b.PointToScreen(new Point(b.ActualWidth / 2, b.ActualHeight / 2));
            return $"{SnapMaxButton.HitAt(hwnd, p)} at {(int)p.X},{(int)p.Y}";
        }
        var middle = chrome.Snap.MiddleForQa();
        string found = "none";
        if (middle is { } g)
        {
            IntPtr at = WindowFromPoint(new Win32.POINT { X = (int)g.X, Y = (int)g.Y });
            _ = Win32.GetWindowThreadProcessId(at, out uint pid);
            found = $"{(at == hwnd ? "this window" : $"0x{at.ToInt64():X}")}, {(pid == Environment.ProcessId ? "this process" : "another process (over this window there)")}";
        }
        // beside the buttons, still in the caption band: a handle to drag by (HTCAPTION)
        var beside = group.PointToScreen(new Point(-40, group.ActualHeight / 2));
        log.AppendLine($"{label}: close {At(close)} · minimize {At(minimize)} · maximize {chrome.Snap.HitForQa()} (HTMAXBUTTON = {Win32.HTMAXBUTTON}; WindowFromPoint: {found}) · beside them {SnapMaxButton.HitAt(hwnd, beside)} (HTCAPTION = 2, HTCLIENT = 1)");
    }

    /// A non-client mouse message as Windows sends it over a hit-test area (to this run's window only).
    private static void Press(IntPtr hwnd, Point screen, int hit, int msg)
    {
        IntPtr lp = new(((int)screen.Y << 16) | ((int)screen.X & 0xFFFF));
        Win32.SendMessage(hwnd, (uint)msg, new IntPtr(hit), lp);
    }

    /// The window as Windows composes it, alone (PrintWindow), as a PNG in `dir`.
    private static BitmapSource GrabWindow(IntPtr hwnd, string dir, string name)
    {
        var shot = PrintedWindow(hwnd);
        Save(shot, Path.Combine(dir, name + ".png"));
        return shot;
    }

    /// The window with Windows' frame (corners, outline, shadow) on this run's ground, from the screen: only when every
    /// point of it checked belongs to this process (otherwise another program's window is over it, and it is skipped).
    private static void Framed(StringBuilder log, IntPtr hwnd, string dir, string name)
    {
        _ = DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var rc, Marshal.SizeOf<Win32.RECT>());
        int left = rc.Left - 20, top = rc.Top - 20, width = rc.Right - rc.Left + 40, height = rc.Bottom - rc.Top + 40;
        for (int y = top; y < top + height; y += 20)
            for (int x = left; x < left + width; x += 20)
            {
                _ = Win32.GetWindowThreadProcessId(WindowFromPoint(new Win32.POINT { X = x, Y = y }), out uint pid);
                if (pid == Environment.ProcessId) continue;
                log.AppendLine($"{name}: skipped, another program's window over {x},{y}");
                return;
            }
        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr bmp = CreateCompatibleBitmap(screen, width, height);
        IntPtr old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, width, height, screen, left, top, 0x00CC0020 | 0x40000000);
        SelectObject(mem, old);
        var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        Win32.DeleteObject(bmp);
        DeleteDC(mem);
        _ = Win32.ReleaseDC(IntPtr.Zero, screen);
        Save(src, Path.Combine(dir, name + ".png"));
    }

    /// The window's pixels (its whole window rectangle) as Windows composes them, whatever is over it on the screen.
    private static BitmapSource PrintedWindow(IntPtr hwnd)
    {
        Win32.GetWindowRect(hwnd, out var r);
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr bmp = CreateCompatibleBitmap(screen, width, height);
        IntPtr old = SelectObject(mem, bmp);
        PrintWindow(hwnd, mem, PW_RENDERFULLCONTENT);
        SelectObject(mem, old);
        var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        Win32.DeleteObject(bmp);
        DeleteDC(mem);
        _ = Win32.ReleaseDC(IntPtr.Zero, screen);
        src.Freeze();
        return src;
    }

    private static void Save(BitmapSource picture, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    /// How two pictures of a window differ.
    private static string Differ(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return $"size {a.PixelWidth}×{a.PixelHeight} → {b.PixelWidth}×{b.PixelHeight}";
        int w = a.PixelWidth, h = a.PixelHeight, stride = w * 4;
        byte[] pa = new byte[stride * h], pb = new byte[stride * h];
        new FormatConvertedBitmap(a, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(pa, stride, 0);
        new FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(pb, stride, 0);
        int differ = 0, inside = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                inside++;
                int i = y * stride + x * 4;
                if (pa[i] != pb[i] || pa[i + 1] != pb[i + 1] || pa[i + 2] != pb[i + 2]) differ++;
            }
        return differ == 0 ? $"identical ({inside} pixels)" : $"{differ} of {inside} pixels differ";
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Win32.POINT p);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    private const int GWL_STYLE = -16;
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    private const long WS_MAXIMIZE = 0x01000000, WS_MINIMIZE = 0x20000000;
    private const int SW_SHOWMINNOACTIVE = 7, SW_SHOWNOACTIVATE = 4;
    [DllImport("user32.dll")] private static extern bool LockSetForegroundWindow(uint code);
    private const uint LSFW_LOCK = 1, LSFW_UNLOCK = 2;
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Win32.RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Win32.POINT p);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    private const uint PW_RENDERFULLCONTENT = 2;
}
