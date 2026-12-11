using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The colour picker: the screen frozen under one window per monitor; the arrow's tip is the pixel picked, and under the
/// arrow a lens (11 × 11 pixels, ×10 at first, a frame on that pixel) with its colour on a card beside it (PickLens), the
/// keys in a bar along the screen's top (PickKeys); click picks, ←↑↓→ nudge one
/// pixel (Shift: ten), 1 / 3 / 5 pick the colour as the mean of 1 × 1, 3 × 3 or 5 × 5 pixels around the tip, the wheel
/// zooms the magnifier, Enter picks, Esc / right click cancels. The overlays share one tip (PickSession): only the
/// monitor under it shows the lens and has the keyboard, and the arrows carry it on to the next monitor. PickSeveral
/// also collects: Shift+click (or Shift+Enter) adds the colour and the overlays stay; a click adds the last one and ends,
/// Esc ends with those collected.
internal static class ColorPick
{
    /// the magnifier's steps, from the widest view to the closest: pixels across, and the zoom that keeps it about as big
    private static readonly int[] Spans = { 21, 15, 11, 7, 5 }, Zooms = { 5, 7, 10, 15, 21 };
    private const int DefaultStep = 2, NudgeFar = 10, SampleMax = 5;

    /// The sample sizes the keys 1, 3 and 5 pick (the bar of keys lights the one in use).
    private static readonly int[] SampleSizes = { 1, 3, SampleMax };

    /// The lens and its card keep this far from the screen's edges; the keys step aside while the arrow is this near them.
    private const double ScreenMargin = 8, KeysClear = 12;

    // kept for the run of the app, so the next pick starts as the last one was left
    private static int step = DefaultStep, sample = 1;

    /// One colour from the screen, or null when the pick was called off (Shift+click picks like a click).
    public static async Task<Color?> Pick() => await Run(false) is [var c, ..] ? c : null;

    /// The colours picked, in order: one for a plain click, more after Shift+clicks; none when the pick was called off.
    public static Task<IReadOnlyList<Color>> PickSeveral() => Run(true);

    /// QA (--qa-pick): a pick of several on the real monitors whose tip `drive` moves in place of the mouse and the keys
    /// (neither is read); the colours collected once it returns.
    internal static Task<IReadOnlyList<Color>> RunForQa(Func<PickQa, Task> drive) => Run(true, drive);

    private static async Task<IReadOnlyList<Color>> Run(bool several, Func<PickQa, Task>? drive = null)
    {
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77), vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        // WPF's copy alone (no desktop-sized array beside it, 28 MB for two 2560 × 1440 monitors); a pixel is read from it
        var desktop = ScreenGrab.GrabDesktop(new ScreenRect(vx, vy, vw, vh));
        if (desktop is null) return Array.Empty<Color>();
        var block = new byte[SampleMax * SampleMax * 4]; // the sampled pixels, read again into it at every move
        var monitors = new List<ScreenRect>();
        foreach (IntPtr mon in Launcher.Monitors())
        {
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(mon, ref info)) continue;
            var m = info.rcMonitor;
            monitors.Add(new ScreenRect(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top));
        }
        Win32.GetCursorPos(out var cur);
        var session = new PickSession(monitors, several, cur.X, cur.Y);
        var done = new TaskCompletionSource<IReadOnlyList<Color>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = new List<Window>();
        var redraws = new List<Action>();
        int active = -1; // the overlay given the keyboard last
        // the mean of the sample × sample pixels around (x, y); at the picture's edge only the pixels inside it count
        Color At(int x, int y)
        {
            x = Math.Clamp(x - vx, 0, vw - 1);
            y = Math.Clamp(y - vy, 0, vh - 1);
            int reach = sample / 2, left = Math.Max(x - reach, 0), top = Math.Max(y - reach, 0);
            int cols = Math.Min(x + reach, vw - 1) - left + 1, rows = Math.Min(y + reach, vh - 1) - top + 1;
            desktop.CopyPixels(new Int32Rect(left, top, cols, rows), block, cols * 4, 0);
            return PixelAverage.Of(block, cols * rows);
        }
        // the pick ends with the colours collected, and the one under the tip after them (`tip`: a click, Enter)
        void Finish(bool tip)
        {
            if (done.Task.IsCompleted) return;
            if (tip) session.Collect(At(session.X, session.Y));
            done.TrySetResult(session.Collected.ToArray());
            foreach (var w in windows.ToArray())
                try
                {
                    w.Close();
                }
                catch (InvalidOperationException)
                {
                    // already closing
                }
        }
        // the tip moved, or the view or the collection changed: every overlay draws again (the lens on the one under the
        // tip, hidden on the others), and that one is given the keyboard
        void Changed()
        {
            if (done.Task.IsCompleted) return;
            foreach (var redraw in redraws) redraw();
            int owner = session.Owner;
            if (owner == active || owner < 0 || owner >= windows.Count || !windows[owner].IsLoaded) return;
            active = owner;
            Unattended.Activate(windows[owner]); // one of Bloom's own is in front, so no foreground hand-over is needed
        }
        for (int i = 0; i < monitors.Count; i++)
        {
            var (w, redraw) = Overlay(desktop, session, i, vx, vy, At, Finish, Changed, drive is null);
            windows.Add(w);
            redraws.Add(redraw);
        }
        foreach (var w in windows) w.Show();
        if (session.Owner is int start and >= 0 && start < windows.Count)
        {
            active = start;
            Unattended.Activate(windows[start]);
            Win32.ForceForeground(new WindowInteropHelper(windows[start]).Handle);
        }
        if (drive is not null)
        {
            await drive(new PickQa(session, windows, At, Changed, (s, n) =>
            {
                (step, sample) = (s, n);
                Changed();
            }));
            Finish(false);
        }
        var picked = await done.Task;
        // the closed overlays' last frame goes first, then the desktop's native buffers now rather than at a GC
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
        ScreenGrab.LetGo(desktop);
        Core.MemoryTrim.AfterBigWork("colour picker"); // the overlays' managed side waits for a GC
        return picked;
    }

    /// The overlay on monitor `index`, and what draws it again from the session; `input`: its mouse and keys move the
    /// tip and pick (a QA run moves it itself).
    private static (Window w, Action redraw) Overlay(BitmapSource desktop, PickSession session, int index, int vx, int vy, Func<int, int, Color> at, Action<bool> finish, Action changed, bool input)
    {
        var mon = session.Monitors[index];
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false, // the one under the tip is activated, not each as it shows
            Topmost = true,
            Background = Brushes.Black,
            Cursor = Cursors.Arrow, // its tip is the pixel: nothing to guess
            Tag = mon,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            Width = 100,
            Height = 100,
        };
        var root = new Grid();
        root.Children.Add(ScreenGrab.Frozen(desktop, new Int32Rect(mon.X - vx, mon.Y - vy, mon.Width, mon.Height)));
        var canvas = new Canvas();
        root.Children.Add(canvas);

        // the lens with its card under the arrow (one brush moved over the desktop picture: a CroppedBitmap a move held
        // the picture until a GC), and the keys along the screen's top
        var lens = new PickLens(desktop);
        var mag = lens.Root;
        canvas.Children.Add(mag);
        var keys = new PickKeys(SampleSizes, session.Several);
        root.Children.Add(keys.Root);
        w.Content = root;

        // physical pixels per WPF unit on this monitor, from the window's own size (right after a move between monitors
        // of different scaling, the reported DPI can still be the old one)
        double Scale() => root.ActualWidth > 0 ? mon.Width / root.ActualWidth : VisualTreeHelper.GetDpi(w).DpiScaleX;
        // the zoom step, sample size and count collected this overlay drew last (another overlay may have changed them)
        int viewStep = -1, viewSample = -1, viewCollected = -1;
        int span = Spans[step];
        void Show()
        {
            if (viewCollected != session.Collected.Count)
            {
                viewCollected = session.Collected.Count;
                lens.Collected(session.Collected);
                keys.Collecting(viewCollected > 0);
            }
            if (viewStep != step || viewSample != sample)
            {
                (viewStep, viewSample) = (step, sample);
                span = Spans[step];
                lens.View(span, Zooms[step], sample);
                keys.Sample(sample);
                if (w.IsLoaded) mag.UpdateLayout(); // placed below by its new size
            }
            if (!w.IsLoaded) return; // placed once it is laid out (Loaded)
            if (session.Owner != index)
            {
                mag.Visibility = Visibility.Hidden;
                keys.Root.Visibility = Visibility.Visible;
                return;
            }
            mag.Visibility = Visibility.Visible;
            int px = session.X, py = session.Y;
            int sx = Math.Clamp(px - vx - span / 2, 0, desktop.PixelWidth - span), sy = Math.Clamp(py - vy - span / 2, 0, desktop.PixelHeight - span);
            lens.Show(new Rect(sx, sy, span, span), at(px, py));
            // the lens under the arrow, centred on its tip, its card on the right or, without room there, on the left;
            // above the arrow near the bottom edge
            double scale = Scale(), lx = (px - mon.X) / scale, ly = (py - mon.Y) / scale;
            if (mag.ActualWidth <= 0) mag.UpdateLayout();
            double mw = mag.ActualWidth, mh = mag.ActualHeight;
            lens.Flipped = lx - lens.LensMiddle(false) + mw > w.ActualWidth - ScreenMargin;
            double arrow = SystemParameters.CursorHeight * 0.7; // the arrow takes the top of its cursor box
            double left = Math.Clamp(lx - lens.LensMiddle(lens.Flipped), ScreenMargin, Math.Max(ScreenMargin, w.ActualWidth - mw - ScreenMargin));
            double top = ly + arrow + 6 + mh > w.ActualHeight - ScreenMargin ? ly - mh - 12 : ly + arrow + 6;
            Canvas.SetLeft(mag, left);
            Canvas.SetTop(mag, top);
            // the keys step aside while the arrow is on them (and come back once it leaves)
            var bar = new Rect(keys.Root.TranslatePoint(new Point(0, 0), root), keys.Root.RenderSize);
            bar.Inflate(KeysClear, KeysClear);
            keys.Root.Visibility = bar.Contains(new Point(lx, ly)) ? Visibility.Hidden : Visibility.Visible;
        }
        Show(); // the view and the keys as the last pick left them, before the window shows
        w.SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            Glass.ToolWindow(w);
            Win32.SetWindowPos(h, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        };
        // a monitor with another scale: WPF resizes the window by the scale ratio on the move, so cover the monitor again
        w.DpiChanged += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(w).Handle, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        w.Loaded += (_, _) => Show();
        w.SizeChanged += (_, _) => Show(); // the window reached the monitor's size: place the magnifier again
        // closed some other way (Alt+F4): the pick ends too, or the picker would wait for it until Bloom quits
        w.Closed += (_, _) => finish(false);
        if (input) Input(w, session, mon, at, finish, changed);
        return (w, Show);
    }

    /// The overlay's mouse and keys: the tip moved, the view changed, a colour picked or collected, the pick ended.
    private static void Input(Window w, PickSession session, ScreenRect mon, Func<int, int, Color> at, Action<bool> finish, Action changed)
    {
        // the pointer read in physical pixels as Windows has it, so the tip lands on the same pixel at any scaling (a
        // position turned back from WPF units can round one short and hold an arrow key in place)
        w.MouseMove += (_, _) =>
        {
            Win32.GetCursorPos(out var c);
            session.MoveTo(Math.Clamp(c.X, mon.X, mon.X + mon.Width - 1), Math.Clamp(c.Y, mon.Y, mon.Y + mon.Height - 1));
            changed();
        };
        // Shift+click (or Shift+Enter) in a pick of several: the colour collected, the pick goes on until the collection fills
        void PickHere()
        {
            if (session.Several && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                if (session.Collect(at(session.X, session.Y))) finish(false);
                else changed();
                return;
            }
            finish(true);
        }
        w.MouseLeftButtonUp += (_, _) => PickHere();
        w.MouseRightButtonUp += (_, _) => finish(false);
        // wheel up: closer (fewer, larger pixels)
        w.MouseWheel += (_, e) =>
        {
            int next = Math.Clamp(step + Math.Sign(e.Delta), 0, Spans.Length - 1);
            if (next == step) return;
            step = next;
            changed();
        };
        w.KeyDown += (_, e) =>
        {
            int size = e.Key switch
            {
                Key.D1 or Key.NumPad1 => 1,
                Key.D3 or Key.NumPad3 => 3,
                Key.D5 or Key.NumPad5 => 5,
                _ => 0,
            };
            if (size > 0)
            {
                sample = size;
                changed();
                e.Handled = true;
                return;
            }
            int move = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? NudgeFar : 1;
            switch (e.Key)
            {
                case Key.Escape:
                    finish(false);
                    return;
                case Key.Enter:
                    PickHere();
                    e.Handled = true;
                    return;
                case Key.Left: session.Nudge(-move, 0); break;
                case Key.Right: session.Nudge(move, 0); break;
                case Key.Up: session.Nudge(0, -move); break;
                case Key.Down: session.Nudge(0, move); break;
                default: return;
            }
            Win32.SetCursorPos(session.X, session.Y);
            changed();
            e.Handled = true;
        };
        w.Deactivated += (_, _) =>
        {
            if (!w.IsMouseOver && Win32.GetForegroundWindow() is var fg && !Ours(fg)) finish(false);
        };
    }

    private static bool Ours(IntPtr hwnd)
    {
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == Environment.ProcessId;
    }
}
