using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// A rectangle of the screen in physical pixels (virtual-screen coordinates).
internal readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width < 4 || Height < 4;
}

/// Screen pictures for OCR: the whole desktop frozen under one dimmed window per monitor, a
/// rectangle dragged over it (Esc cancels); and later grabs of the same rectangle for live mode.
/// With `draw` (화면 캡처) the screen stays frozen after the drag for the pen and highlighter (DrawLayer).
internal static class ScreenGrab
{
    /// The picked rectangle and its pixels (BGRA), or null when cancelled. With `draw`, the pixels have the ink in
    /// them and `then` is what the drawing bar chose (capture · pin · ask · palette · save); otherwise `then` is null.
    public static Task<(ScreenRect rect, byte[] bgra, string? then)?> Pick(string hint, bool draw = false)
    {
        var owner = Dispatcher.CurrentDispatcher;
        var preferences = DrawPreferences.Capture();
        var theme = DrawTheme.Capture();
        var persist = DrawPreferences.PersistOn(owner, changed => changed.Save());
        return CaptureDispatcher.Run(abort => PickOnDispatcher(hint, draw, preferences, theme, persist, abort));
    }

    private static async Task<(ScreenRect rect, byte[] bgra, string? then)?> PickOnDispatcher(string hint, bool draw,
        DrawPreferences preferences, DrawTheme theme, Action<DrawPreferences> persist, CancellationToken abort)
    {
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77), vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        var desktop = GrabDesktop(new ScreenRect(vx, vy, vw, vh));
        if (desktop is null) return null;
        var done = new TaskCompletionSource<(ScreenRect rect, string? then)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = new List<Window>();
        var board = new PickBoard();
        DrawLayer? layer = null;
        void CloseWindows()
        {
            foreach (var w in windows.ToArray())
                try { w.Close(); }
                catch (InvalidOperationException) { /* already closing */ }
        }
        void Finish(ScreenRect? r, string? then = null)
        {
            // done first: closing an overlay deactivates it, and its Deactivated calls back in here
            if (!done.TrySetResult(r is { } x && then != "" ? (x, then) : null)) return;
            CloseWindows();
        }
        // Only CaptureDispatcher cancels this token, on this same STA after a routed-input callback fails.
        using var cancellation = abort.Register(() => Finish(null));
        try
        {
            foreach (IntPtr mon in Launcher.Monitors())
            {
                var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
                if (!Win32.GetMonitorInfo(mon, ref info)) continue;
                var island = NoticeIsland.FindPixels(mon); // in the frozen picture too: the hint and the bar keep off it
                var m = info.rcMonitor;
                var wa = info.rcWork;
                windows.Add(Overlay(desktop, new ScreenRect(m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top), vx, vy, hint, r => Finish(r),
                    !draw ? null : (canvas, sel, room, r, keepOff) => layer = new DrawLayer(canvas, sel, room, then => Finish(r, then), preferences, theme, persist, keepOff), () => layer,
                    DrawTheme.Brush(theme.Accent), board, new ScreenRect(wa.Left, wa.Top, wa.Right - wa.Left, wa.Bottom - wa.Top), island));
            }
            if (windows.Count == 0) return null;
            foreach (var w in windows) w.Show();
            // the window under the mouse takes the keyboard (Esc)
            Win32.GetCursorPos(out var cur);
            foreach (var w in windows)
                if (w.Tag is ScreenRect r && cur.X >= r.X && cur.X < r.X + r.Width && cur.Y >= r.Y && cur.Y < r.Y + r.Height)
                {
                    Unattended.Activate(w);
                    Win32.ForceForeground(new WindowInteropHelper(w).Handle);
                }
            var picked = await done.Task;
            if (picked is not { rect.IsEmpty: false } p) return null;
            var rect = p.rect;
            var px = Crop(desktop, rect.X - vx, rect.Y - vy, rect.Width, rect.Height);
            return (rect, layer?.Merge(px, rect.Width, rect.Height) ?? px, p.then);
        }
        finally
        {
            CloseWindows();
            // the closed windows' last frame goes first, then the desktop's native buffers now rather than at a GC
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            LetGo(desktop);
            // what is left (the crop, the managed side of the windows) waits for a GC
            Core.MemoryTrim.AfterBigWork(draw ? "capture" : "Lens");
        }
    }

    /// One monitor's frozen picture. `startDraw` (화면 캡처) turns a finished drag into the drawing layer instead of
    /// the answer; `drawing` is that layer once any monitor has it (the other monitors then stay still). `board` is
    /// shared by every monitor's overlay: a drag from one onto another shows on both. The hint keeps inside `work` (the
    /// monitor's work area: off the taskbar's picture) and off `island` and the picked area; `startDraw` is told what its
    /// bar keeps off (in the overlay's DIPs). Both are physical pixels.
    internal static Window Overlay(BitmapSource desktop, ScreenRect mon, int vx, int vy, string hint, Action<ScreenRect?> finish,
        Func<Canvas, Rect, Size, ScreenRect, IReadOnlyList<Rect>, DrawLayer>? startDraw, Func<DrawLayer?> drawing, Brush accent,
        PickBoard? board = null, ScreenRect? work = null, Rect? island = null)
    {
        board ??= new PickBoard();
        var w = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            // only the one under the mouse is activated (in Pick): showing the next monitor's one activated would
            // deactivate the first, which reads as "another app came forward" and cancelled Lens at once
            ShowActivated = false,
            Background = Brushes.Black,
            Cursor = Cursors.Cross,
            Tag = mon,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            Width = 100,
            Height = 100,
        };
        var root = new Grid();
        root.Children.Add(Frozen(desktop, new Int32Rect(mon.X - vx, mon.Y - vy, mon.Width, mon.Height)));
        var canvas = new Canvas();
        // the dimmed screen around the area: four bands sized in place as the area changes (DimBands), not a path made
        // anew for every move of the mouse. On whole pixels, so no seam shows where two bands meet; the area's own edge
        // is under the frame's line
        var dim = new Canvas();
        RenderOptions.SetEdgeMode(dim, EdgeMode.Aliased);
        var shade = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0));
        shade.Freeze();
        var bands = new Rectangle[4];
        for (int i = 0; i < bands.Length; i++) dim.Children.Add(bands[i] = new Rectangle { Fill = shade });
        var frame = new Rectangle { Stroke = accent, StrokeThickness = 1.5, Visibility = Visibility.Collapsed };
        var size = new SmoothBorder
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1E, 0x19, 0x1C)),
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(7, 2, 7, 3),
            Child = Theme.T("", 11.5, Palette.OffWhiteBrush, Theme.Medium, false),
            Visibility = Visibility.Collapsed,
        };
        canvas.Children.Add(dim);
        canvas.Children.Add(frame);
        canvas.Children.Add(size);
        root.Children.Add(canvas);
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
            Child = Theme.T(Tr($"{hint}  ·  Esc 취소", $"{hint}  ·  Esc to cancel"), 13, Palette.OffWhiteBrush, Theme.Medium, false),
        };
        root.Children.Add(tip);
        w.Content = root;

        Win32.POINT? from = null; // where the drag began, in physical pixels
        ScreenRect? shown = null; // the shared selection as this overlay draws it
        bool labelled = false;
        double Scale() => VisualTreeHelper.GetDpi(w).DpiScaleX;
        void Paint(ScreenRect? picked, bool label)
        {
            if (picked is { Width: > 0 }) tip.Visibility = Visibility.Collapsed; // a drag began, on any monitor
            // an area that keeps off this monitor is none here: only the overlays it reaches are drawn again as it moves
            var here = picked is { } area && (label || Reaches(area, mon)) ? picked : null;
            if (here == shown && label == labelled) return;
            shown = here;
            labelled = label;
            Draw();
        }
        static void Band(Rectangle band, Rect at)
        {
            Canvas.SetLeft(band, at.X);
            Canvas.SetTop(band, at.Y);
            band.Width = at.Width;
            band.Height = at.Height;
        }
        Rect? Local(Rect? r) => r is { } x ? new Rect((x.X - mon.X) / Scale(), (x.Y - mon.Y) / Scale(), x.Width / Scale(), x.Height / Scale()) : null;
        // the hint where it covers neither the island nor the area (null: none yet), inside the work area; its box
        Rect PlaceTip(Rect? area)
        {
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var room = new Size(w.ActualWidth, w.ActualHeight);
            double top = TipTop(tip.DesiredSize, room, ToLocal(work ?? mon, mon, Scale()), Local(island), area);
            tip.Margin = new Thickness(0, top, 0, 0);
            return new Rect((room.Width - tip.DesiredSize.Width) / 2, top, tip.DesiredSize.Width, tip.DesiredSize.Height);
        }
        // the shared selection, this monitor's part of it (the window clips the rest); the size beside it on one monitor
        void Draw()
        {
            var picked = shown;
            var sel = picked is { Width: > 0 } p ? ToLocal(p, mon, Scale()) : Rect.Empty;
            var (above, below, left, right) = DimBands(new Size(w.ActualWidth, w.ActualHeight), sel);
            Band(bands[0], above);
            Band(bands[1], below);
            Band(bands[2], left);
            Band(bands[3], right);
            frame.Visibility = sel.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            size.Visibility = sel.IsEmpty || !labelled ? Visibility.Collapsed : Visibility.Visible;
            if (sel.IsEmpty) return;
            Canvas.SetLeft(frame, sel.X);
            Canvas.SetTop(frame, sel.Y);
            frame.Width = sel.Width;
            frame.Height = sel.Height;
            ((TextBlock)size.Child).Text = $"{picked!.Value.Width} × {picked.Value.Height}";
            Canvas.SetLeft(size, Math.Max(0, sel.X));
            // below the area; above it when the screen ends; inside its bottom when its top is on another monitor
            Canvas.SetTop(size, sel.Bottom + 6 <= w.ActualHeight - 24 ? sel.Bottom + 6 : sel.Y - 26 >= 0 ? sel.Y - 26 : Math.Max(0, sel.Bottom - 30));
        }
        board.Join(mon, Paint);
        // the pointer in physical pixels: off this window (on a monitor with another scale) its DIPs don't map back
        static Win32.POINT Pointer()
        {
            Win32.GetCursorPos(out var p);
            return p;
        }
        w.SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            // Capture has its own UI thread but still shares WPF's renderer. Keep the animated
            // full-screen selection/ink surface off the hardware path without changing other windows.
            if (HwndSource.FromHwnd(h)?.CompositionTarget is { } target)
            {
                target.RenderMode = RenderMode.SoftwareOnly;
                Bloom.Core.Log.Write($"capture overlay {mon.Width}x{mon.Height} render={target.RenderMode}");
            }
            Glass.ToolWindow(w);
            Win32.SetWindowPos(h, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        };
        // moved onto a monitor with another scale, WPF resizes the window by the scale ratio (a 100 % monitor beside a
        // 150 % one got a 1280x720 overlay on its 1920x1080): cover the monitor again
        w.DpiChanged += (_, _) => Win32.SetWindowPos(new WindowInteropHelper(w).Handle, Win32.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, Win32.SWP_NOACTIVATE);
        w.Loaded += (_, _) =>
        {
            Draw();
            if (drawing() is null) PlaceTip(null);
        };
        w.SizeChanged += (_, _) =>
        {
            Draw();
            if (drawing() is null) PlaceTip(null);
        };
        w.MouseLeftButtonDown += (_, e) =>
        {
            if (drawing() is not null) return;
            from = Pointer();
            w.CaptureMouse();
            tip.Visibility = Visibility.Collapsed;
        };
        w.MouseMove += (_, e) =>
        {
            if (from is { } a) board.Show(Between(a, Pointer()), mon);
        };
        w.MouseLeftButtonUp += (_, e) =>
        {
            if (from is not { } a) return;
            w.ReleaseMouseCapture();
            var picked = Between(a, Pointer());
            from = null;
            if (startDraw is null || picked.IsEmpty)
            {
                finish(picked);
                return;
            }
            board.Settle(picked); // without the size: the bar takes its place
            ((TextBlock)tip.Child).Text = DrawLayer.Hint;
            tip.Visibility = Visibility.Visible;
            var area = ToLocal(picked, mon, Scale());
            var hintBox = PlaceTip(area);
            var keepOff = Local(island) is { } isl ? new[] { hintBox, isl } : new[] { hintBox };
            startDraw(canvas, area, new Size(w.ActualWidth, w.ActualHeight), picked, keepOff);
        };
        w.MouseRightButtonUp += (_, _) =>
        {
            if (drawing() is null) finish(null); // a stray right click must not throw the drawing away
        };
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) finish(null);
            else if (drawing() is { } d && d.HandleKey(e)) e.Handled = true;
        };
        w.Deactivated += (_, _) =>
        {
            // another app came forward (Alt+Tab): give up rather than leave a frozen screen behind
            if (from is null && !w.IsMouseOver && Win32.GetForegroundWindow() is var fg && !IsOurs(fg)) finish(null);
        };
        // closed some other way (Alt+F4): the pick ends too, or Bloom Lens would wait for it until Bloom quits
        w.Closed += (_, _) => finish(null);
        return w;
    }

    /// The dimmed screen around `area` in a `room` overlay (DIPs): the bands above it, below it, left and right of it.
    /// Together they cover the room but for the part of the area inside it, and none lies over another. With no area
    /// (empty, or all of it off the room) the bands that are left cover the whole room.
    internal static (Rect above, Rect below, Rect left, Rect right) DimBands(Size room, Rect area)
    {
        if (area.IsEmpty) return (new Rect(room), default, default, default);
        double left = Math.Clamp(area.Left, 0, room.Width), right = Math.Clamp(area.Right, left, room.Width);
        double top = Math.Clamp(area.Top, 0, room.Height), bottom = Math.Clamp(area.Bottom, top, room.Height);
        return (new Rect(0, 0, room.Width, top), new Rect(0, bottom, room.Width, room.Height - bottom),
            new Rect(0, top, left, bottom - top), new Rect(right, top, room.Width - right, bottom - top));
    }

    /// How near a monitor an area counts as on it (physical pixels): one that ends at the monitor's edge, or has no
    /// height yet, is still drawn there.
    private const int FrameReach = 4;

    /// Whether `area` shows on `mon`: it overlaps it, or comes within `FrameReach` of it.
    internal static bool Reaches(ScreenRect area, ScreenRect mon) =>
        area.X - FrameReach < mon.X + mon.Width && area.X + area.Width + FrameReach > mon.X
        && area.Y - FrameReach < mon.Y + mon.Height && area.Y + area.Height + FrameReach > mon.Y;

    private const double TipGap = 28;

    /// The hint's top (DIPs) in a `room` overlay: `TipGap` under the work area's top, or under the island when it would
    /// sit on it; at the work area's bottom instead when the picked `area` is under it at the top (and not there).
    internal static double TipTop(Size tip, Size room, Rect work, Rect? island, Rect? area)
    {
        double x = (room.Width - tip.Width) / 2;
        Rect At(double y) => new(x, y, tip.Width, tip.Height);
        double top = work.Top + TipGap;
        if (island is { } i && i.IntersectsWith(At(top))) top = i.Bottom + 12;
        if (area is { } a && a.IntersectsWith(At(top)))
        {
            double bottom = work.Bottom - TipGap - tip.Height;
            if (!a.IntersectsWith(At(bottom)) && !(island?.IntersectsWith(At(bottom)) ?? false)) return bottom;
        }
        return top;
    }

    /// The rectangle between two physical points.
    internal static ScreenRect Between(Win32.POINT a, Win32.POINT b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// `r` (physical, virtual-screen) in the DIPs of the overlay on `mon` at `scale`; off that monitor where `r` is.
    internal static Rect ToLocal(ScreenRect r, ScreenRect mon, double scale) =>
        new((r.X - mon.X) / scale, (r.Y - mon.Y) / scale, r.Width / scale, r.Height / scale);

    private static bool IsOurs(IntPtr hwnd)
    {
        _ = Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == Environment.ProcessId;
    }

    /// The screen's pixels in this rectangle (BGRA, opaque). Windows marked excluded from capture
    /// (our live-translation panel) are not in it.
    public static byte[]? Grab(ScreenRect r) => Capture(r, bits =>
    {
        var px = new byte[r.Width * r.Height * 4];
        Marshal.Copy(bits, px, 0, px.Length);
        return px;
    });

    /// The same into `buffer`, its first Width × Height × 4 bytes: the array is made only when there is none or it is too
    /// small, so a reader of one area again and again (실시간 번역, every second or two) makes it once. False when the
    /// screen can't be read.
    public static bool Grab(ScreenRect r, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ref byte[]? buffer)
    {
        int length = r.Width * r.Height * 4;
        byte[] into = buffer is { } had && had.Length >= length ? had : new byte[length];
        if (Capture(r, bits =>
            {
                Marshal.Copy(bits, into, 0, length);
                return into;
            }) is null) return false;
        buffer = into;
        return true;
    }

    /// The whole desktop for the picker, from the screen's bitmap straight into WPF's own copy: no desktop-sized array
    /// on the managed heap, whose room the GC kept long after Lens closed (28 MB for two 2560x1440 monitors).
    internal static WriteableBitmap? GrabDesktop(ScreenRect r) => Capture(r, bits => DesktopPicture(bits, r.Width, r.Height));

    /// WPF's own copy of the BGRA pixels at `pixels` (that memory may go as soon as this returns), written once, never
    /// again and never frozen; it belongs to the thread that made it. Not BitmapSource.Create: WPF holds that one's
    /// native copy through handles it keeps nowhere (CachedBitmap.InitFromMemoryPtr, DUCECompatiblePtr), so only a GC
    /// let it go; a WriteableBitmap keeps all of them in its fields, for LetGo (frozen, it turns into the first kind).
    /// Pbgra32, the same bytes for opaque pixels: Bgra32 is not a format WPF's renderer draws, so it kept a converted
    /// copy of the whole picture beside it.
    internal static WriteableBitmap DesktopPicture(IntPtr pixels, int width, int height)
    {
        var picture = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        picture.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * height * 4, width * 4);
        return picture;
    }

    /// `part` of the desktop picture (its pixels), filling its parent, pixel for pixel. A brush over the picture itself,
    /// not a CroppedBitmap: that would be one more object holding the picture's native copy, which LetGo can't reach.
    internal static Rectangle Frozen(BitmapSource desktop, Int32Rect part)
    {
        var brush = new ImageBrush(desktop) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(part.X, part.Y, part.Width, part.Height), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        var fill = new Rectangle { Fill = brush };
        RenderOptions.SetBitmapScalingMode(fill, BitmapScalingMode.NearestNeighbor);
        return fill;
    }

    /// WPF has no Dispose for a picture: the desktop's two native buffers (56 MB for two 2560x1440 monitors) went only
    /// when a GC ran their finalizers, minutes later or not until the next trim. Once its windows are closed, its
    /// handles are closed here and the memory goes at once, or when the renderer lets go of its own reference (counted,
    /// so never under its feet). The picture must not be read or drawn after this.
    internal static void LetGo(WriteableBitmap picture)
    {
        foreach (var field in PictureHandles)
            if (field.GetValue(picture) is SafeHandle h) h.Dispose();
    }

    // the back buffer (also the picture's WIC source and its lock object) and the double-buffered bitmap holding the
    // front one; a WPF without these fields leaves them to the GC, as before
    private static readonly FieldInfo[] PictureHandles = new[]
        {
            (typeof(BitmapSource), "_wicSource"), (typeof(BitmapSource), "_syncObject"),
            (typeof(WriteableBitmap), "_pBackBuffer"), (typeof(WriteableBitmap), "_pDoubleBufferedBitmap"),
        }
        .Select(f => f.Item1.GetField(f.Item2, BindingFlags.NonPublic | BindingFlags.Instance))
        .OfType<FieldInfo>()
        .ToArray();

    /// The screen's pixels in `r`, made opaque, handed to `use` in GDI's bitmap, which is gone once `use` returns.
    private static T? Capture<T>(ScreenRect r, Func<IntPtr, T> use) where T : class
    {
        IntPtr screen = Win32.GetDC(IntPtr.Zero);
        IntPtr mem = Win32.CreateCompatibleDC(screen);
        var bi = new Win32.BITMAPINFOHEADER { biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(), biWidth = r.Width, biHeight = -r.Height, biPlanes = 1, biBitCount = 32 };
        IntPtr bmp = Win32.CreateDIBSection(screen, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        try
        {
            if (bmp == IntPtr.Zero) return null;
            IntPtr old = Win32.SelectObject(mem, bmp);
            bool ok = Win32.BitBlt(mem, 0, 0, r.Width, r.Height, screen, r.X, r.Y, 0x00CC0020 | 0x40000000 /* SRCCOPY | CAPTUREBLT */);
            Win32.SelectObject(mem, old);
            if (!ok) return null;
            Opaque(bits, r.Width * r.Height);
            return use(bits);
        }
        finally
        {
            if (bmp != IntPtr.Zero) Win32.DeleteObject(bmp);
            Win32.DeleteDC(mem);
            _ = Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// BitBlt leaves every alpha byte 0: each pixel made opaque where it lies.
    private static unsafe void Opaque(IntPtr bits, int pixels)
    {
        uint* p = (uint*)bits;
        for (int i = 0; i < pixels; i++) p[i] |= 0xFF000000;
    }

    internal static byte[] Crop(BitmapSource src, int x, int y, int w, int h)
    {
        var dst = new byte[w * h * 4];
        // Coordinates are physical desktop pixels, independent of each overlay's DIP scale.
        src.CopyPixels(new Int32Rect(x, y, w, h), dst, w * 4, 0);
        return dst;
    }

    public static byte[] Crop(byte[] src, int srcWidth, int x, int y, int w, int h)
    {
        var dst = new byte[w * h * 4];
        for (int row = 0; row < h; row++)
            Buffer.BlockCopy(src, ((y + row) * srcWidth + x) * 4, dst, row * w * 4, w * 4);
        return dst;
    }

    /// The pixels as the OCR engine in use reads them best: Windows' reads small screen text better twice as large (its
    /// model was trained on bigger glyphs), RapidOCR at its own size (Ocr.UpscalesSmallText). `scale` = picture / screen.
    public static (byte[] bgra, int width, int height, double scale) ForOcr(byte[] bgra, int width, int height) =>
        Ocr.UpscalesSmallText ? Twice(bgra, width, height) : (bgra, width, height, 1);

    /// Small pictures (600 pixels high or less) twice as large; larger ones as they are.
    public static (byte[] bgra, int width, int height, double scale) Twice(byte[] bgra, int width, int height)
    {
        if (height > 600 || width * 2 > 4000 || height * 2 > 4000) return (bgra, width, height, 1);
        var src = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var big = new TransformedBitmap(src, new ScaleTransform(2, 2));
        var px = new byte[width * 2 * height * 2 * 4];
        big.CopyPixels(px, width * 2 * 4, 0);
        return (px, width * 2, height * 2, 2);
    }
}

/// The area being dragged, in physical pixels, shared by every monitor's overlay: each draws its own part of it, so a
/// drag from one monitor onto another shows on both (it showed only on the one it began on, clipped at its edge).
internal sealed class PickBoard
{
    private readonly List<(ScreenRect mon, Action<ScreenRect?, bool> paint)> overlays = new();
    private bool settled;

    /// An overlay on `mon`; `paint` draws the area (null: none) and, when told, its size.
    public void Join(ScreenRect mon, Action<ScreenRect?, bool> paint) => overlays.Add((mon, paint));

    /// The area on every monitor, its size on the one holding its bottom-left corner (`from`'s when none does: a gap
    /// between monitors of different sizes). Nothing once the area is settled.
    public void Show(ScreenRect? area, ScreenRect from)
    {
        if (settled) return;
        var label = area is { } a ? LabelMonitor(a, from) : from;
        foreach (var (mon, paint) in overlays) paint(area, mon == label);
    }

    /// The area picked for drawing on: shown on every monitor without its size, and kept.
    public void Settle(ScreenRect area)
    {
        if (settled) return;
        foreach (var (_, paint) in overlays) paint(area, false);
        settled = true;
    }

    internal ScreenRect LabelMonitor(ScreenRect area, ScreenRect from)
    {
        int x = area.X, y = area.Y + Math.Max(0, area.Height - 1);
        foreach (var (mon, _) in overlays)
            if (x >= mon.X && x < mon.X + mon.Width && y >= mon.Y && y < mon.Y + mon.Height) return mon;
        return from;
    }
}
