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
using System.Windows.Shapes;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The colour picker: the screen frozen under one window per monitor; the arrow's tip is the pixel picked, and under the
/// arrow a magnifier (11 × 11 pixels, ×10 at first, a frame on that pixel) with its colour; click picks, ←↑↓→ nudge one
/// pixel (Shift: ten), 1 / 3 / 5 pick the colour as the mean of 1 × 1, 3 × 3 or 5 × 5 pixels around the tip, the wheel
/// zooms the magnifier, Enter picks, Esc / right click cancels.
internal static class ColorPick
{
    /// the magnifier's steps, from the widest view to the closest: pixels across, and the zoom that keeps it about as big
    private static readonly int[] Spans = { 21, 15, 11, 7, 5 }, Zooms = { 5, 7, 10, 15, 21 };
    private const int DefaultStep = 2, NudgeFar = 10, SampleMax = 5;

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

        // the magnifier: zoomed pixels, a cross on the middle one, the colour and its hex under it
        // one brush moved over the desktop picture (a CroppedBitmap a move held the picture until a GC)
        int span = Spans[step], mult = Zooms[step];
        var zoomed = ScreenGrab.Frozen(desktop, new Int32Rect(0, 0, span, span));
        var zoom = (ImageBrush)zoomed.Fill;
        var lens = new Grid { ClipToBounds = true };
        lens.Children.Add(zoomed);
        // the frame round the sampled pixels: two rectangles, a light one inside a dark one
        var frameIn = new Rectangle { Stroke = Palette.OffWhiteBrush, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var frameOut = new Rectangle { Stroke = Brushes.Black, StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 };
        lens.Children.Add(frameIn);
        lens.Children.Add(frameOut);
        var picked = new SolidColorBrush(); // the colour under the tip: one brush recoloured, not one made per move
        var swatch = new SmoothBorder { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = picked, BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0) };
        var hex = Theme.T("", 12.5, Palette.OffWhiteBrush, Theme.Semi, false);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 6, 8, 7) };
        line.Children.Add(swatch);
        line.Children.Add(hex);
        var area = Theme.T("", 12.5, Palette.OffWhiteBrush, Theme.Semi, false); // "3×3": the sampled area, when above one pixel
        area.Opacity = 0.6;
        area.Margin = new Thickness(7, 0, 0, 0);
        line.Children.Add(area);
        var magRadius = Radii.Card(11); // the lens's top corners run 1 px inside it, along its border
        var card = new StackPanel();
        card.Children.Add(new SmoothBorder { CornerRadius = Radii.Top(Radii.Grown(magRadius, -1)), ClipToBounds = true, Child = lens });
        card.Children.Add(line);
        var mag = new SmoothBorder
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x1E, 0x19, 0x1C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = magRadius,
            Child = card,
            IsHitTestVisible = false,
        };
        canvas.Children.Add(mag);
        var tip = new SmoothBorder
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEB, 0x1E, 0x19, 0x1C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(10),
            Padding = new Thickness(14, 8, 14, 9),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 28, 0, 0),
            IsHitTestVisible = false,
            Child = Theme.T(Tr("색을 찍을 곳을 누르세요 · 방향키로 한 칸씩, Shift는 10칸 · 1, 3, 5로 찍는 크기 · 휠로 확대 · Esc 취소", "Click to pick a color · Arrow keys to nudge, Shift for 10 px · 1, 3, 5 for sample size · Scroll to zoom · Esc to cancel"), 13, Palette.OffWhiteBrush, Theme.Medium, false),
        };
        root.Children.Add(tip);
        w.Content = root;

        // physical pixels per WPF unit on this monitor, from the window's own size (right after a move between monitors
        // of different scaling, the reported DPI can still be the old one)
        double Scale() => root.ActualWidth > 0 ? mon.Width / root.ActualWidth : VisualTreeHelper.GetDpi(w).DpiScaleX;
        int px = mon.X + mon.Width / 2, py = mon.Y + mon.Height / 2; // the physical pixel under the arrow's tip
        // the lens, the frame and the "3×3" text follow the zoom step and the sample size
        void ApplyView()
        {
            zoomed.Width = lens.Width = span * mult;
            zoomed.Height = lens.Height = span * mult;
            frameIn.Width = frameIn.Height = sample * mult + 2;
            frameOut.Width = frameOut.Height = sample * mult + 4;
            area.Text = $"{sample}×{sample}";
            area.Visibility = sample > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        ApplyView();
        void Show()
        {
            int sx = Math.Clamp(px - vx - span / 2, 0, desktop.PixelWidth - span), sy = Math.Clamp(py - vy - span / 2, 0, desktop.PixelHeight - span);
            zoom.Viewbox = new Rect(sx, sy, span, span);
            var c = at(px, py);
            picked.Color = c;
            hex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            // the magnifier under the arrow, centred on its tip; above it near the bottom edge
            double scale = Scale(), lx = (px - mon.X) / scale, ly = (py - mon.Y) / scale;
            double mw = mag.ActualWidth > 0 ? mag.ActualWidth : span * mult + 2, mh = mag.ActualHeight > 0 ? mag.ActualHeight : span * mult + 34;
            double arrow = SystemParameters.CursorHeight * 0.7; // the arrow takes the top of its cursor box
            double left = Math.Clamp(lx - mw / 2, 8, Math.Max(8, w.ActualWidth - mw - 8));
            double top = ly + arrow + 6 + mh > w.ActualHeight - 8 ? ly - mh - 12 : ly + arrow + 6;
            Canvas.SetLeft(mag, left);
            Canvas.SetTop(mag, top);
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
            tip.Visibility = Visibility.Collapsed;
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
