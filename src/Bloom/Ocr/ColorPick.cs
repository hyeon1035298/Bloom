using System;
using System.Collections.Generic;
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
/// zooms the magnifier, Enter picks, Esc / right click cancels.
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

    public static async Task<Color?> Pick()
    {
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77), vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        // WPF's copy alone (no desktop-sized array beside it, 28 MB for two 2560 × 1440 monitors); a pixel is read from it
        var desktop = ScreenGrab.GrabDesktop(new ScreenRect(vx, vy, vw, vh));
        if (desktop is null) return null;
        var block = new byte[SampleMax * SampleMax * 4]; // the sampled pixels, read again into it at every move
        var done = new TaskCompletionSource<Color?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = new List<Window>();
        void Finish(Color? c)
        {
            if (!done.TrySetResult(c)) return;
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
        foreach (IntPtr mon in Launcher.Monitors())
        {
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(mon, ref info)) continue;
            var m = info.rcMonitor;
            windows.Add(Overlay(desktop, new ScreenRect(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top), vx, vy, At, Finish));
        }
        foreach (var w in windows) w.Show();
        Win32.GetCursorPos(out var cur);
        foreach (var w in windows)
            if (w.Tag is ScreenRect r && cur.X >= r.X && cur.X < r.X + r.Width && cur.Y >= r.Y && cur.Y < r.Y + r.Height)
            {
                Unattended.Activate(w);
                Win32.ForceForeground(new WindowInteropHelper(w).Handle);
            }
        var picked = await done.Task;
        // the closed overlays' last frame goes first, then the desktop's native buffers now rather than at a GC
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
        ScreenGrab.LetGo(desktop);
        Core.MemoryTrim.AfterBigWork("colour picker"); // the overlays' managed side waits for a GC
        return picked;
    }

    private static Window Overlay(BitmapSource desktop, ScreenRect mon, int vx, int vy, Func<int, int, Color> at, Action<Color?> finish)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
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
        int span = Spans[step], mult = Zooms[step];
        var lens = new PickLens(desktop);
        var mag = lens.Root;
        canvas.Children.Add(mag);
        var keys = new PickKeys(SampleSizes);
        root.Children.Add(keys.Root);
        w.Content = root;

        // physical pixels per WPF unit on this monitor, from the window's own size (right after a move between monitors
        // of different scaling, the reported DPI can still be the old one)
        double Scale() => root.ActualWidth > 0 ? mon.Width / root.ActualWidth : VisualTreeHelper.GetDpi(w).DpiScaleX;
        int px = mon.X + mon.Width / 2, py = mon.Y + mon.Height / 2; // the physical pixel under the arrow's tip
        // the lens, the frame, the "3×3" chip and the lit key follow the zoom step and the sample size
        void ApplyView()
        {
            lens.View(span, mult, sample);
            keys.Sample(sample);
        }
        ApplyView();
        void Show()
        {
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
        w.SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            Glass.ToolWindow(w);
            Win32.SetWindowPos(h, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        };
        // a monitor with another scale: WPF resizes the window by the scale ratio on the move, so cover the monitor again
        w.DpiChanged += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(w).Handle, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        w.Loaded += (_, _) =>
        {
            Win32.GetCursorPos(out var c);
            if (c.X >= mon.X && c.X < mon.X + mon.Width && c.Y >= mon.Y && c.Y < mon.Y + mon.Height)
            {
                px = c.X;
                py = c.Y;
            }
            Show();
        };
        w.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(root);
            double scale = Scale();
            px = Math.Clamp(mon.X + (int)Math.Floor(p.X * scale), mon.X, mon.X + mon.Width - 1);
            py = Math.Clamp(mon.Y + (int)Math.Floor(p.Y * scale), mon.Y, mon.Y + mon.Height - 1);
            Show();
        };
        w.MouseLeftButtonUp += (_, _) => finish(at(px, py));
        w.MouseRightButtonUp += (_, _) => finish(null);
        // a new size of lens or sample: laid out now, so the magnifier is placed by its new size
        void ViewChanged()
        {
            ApplyView();
            mag.UpdateLayout();
            Show();
        }
        // wheel up: closer (fewer, larger pixels)
        w.MouseWheel += (_, e) =>
        {
            int next = Math.Clamp(step + Math.Sign(e.Delta), 0, Spans.Length - 1);
            if (next == step) return;
            step = next;
            span = Spans[step];
            mult = Zooms[step];
            ViewChanged();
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
                ViewChanged();
                e.Handled = true;
                return;
            }
            int move = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? NudgeFar : 1;
            switch (e.Key)
            {
                case Key.Escape:
                    finish(null);
                    return;
                case Key.Enter:
                    finish(at(px, py));
                    return;
                case Key.Left: px -= move; break;
                case Key.Right: px += move; break;
                case Key.Up: py -= move; break;
                case Key.Down: py += move; break;
                default: return;
            }
            px = Math.Clamp(px, mon.X, mon.X + mon.Width - 1);
            py = Math.Clamp(py, mon.Y, mon.Y + mon.Height - 1);
            Win32.SetCursorPos(px, py);
            Show();
            e.Handled = true;
        };
        w.SizeChanged += (_, _) => Show(); // the window reached the monitor's size: place the magnifier again
        w.Deactivated += (_, _) =>
        {
            if (!w.IsMouseOver && Win32.GetForegroundWindow() is var fg && !Ours(fg)) finish(null);
        };
        // closed some other way (Alt+F4): the pick ends too, or the picker would wait for it until Bloom quits
        w.Closed += (_, _) => finish(null);
        return w;
    }

    private static bool Ours(IntPtr hwnd)
    {
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == Environment.ProcessId;
    }
}
