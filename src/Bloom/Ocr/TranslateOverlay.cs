using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// What the translation window lays over the screen: 번역 범위 테두리 (a 1 px line just outside the area live translation
/// reads) and 제자리 번역's covers (each block's translation on its own background, where the original text is). One
/// window the size of the area and its line, clicked through, never active, and left out of screen captures, so neither
/// screenshots nor Bloom's own next reading see it. It draws in physical pixels, whatever the monitor's scale.
internal sealed class TranslateOverlay : Window
{
    /// The line's colour: red, the user's pick (not the accent), as the area of a recording is red.
    public static readonly Color BorderRed = Color.FromRgb(0xFF, 0x3B, 0x3B);

    /// The line's width in physical pixels.
    private const int Line = 1;

    /// A cover's font starts at this share of its lines' height (an OCR line box is about the height of the letters) and
    /// shrinks by ShrinkStep until the translation fits the block, down to MinFontPx.
    private const double FontPerLine = 0.95, ShrinkStep = 0.92, MinFontPx = 8;

    /// Line spacing of a cover's text, in font sizes.
    private const double Leading = 1.25;

    private readonly ScreenRect area;
    private readonly Grid root = new() { IsHitTestVisible = false };
    private readonly Canvas canvas = new() { IsHitTestVisible = false };
    private readonly Canvas covers = new();

    public TranslateOverlay(ScreenRect area, bool border)
    {
        this.area = area;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; // placed in physical pixels once it has a handle
        Top = -32000;
        Width = 1;
        Height = 1;
        canvas.Width = area.Width + 2 * Line;
        canvas.Height = area.Height + 2 * Line;
        Canvas.SetLeft(covers, Line);
        Canvas.SetTop(covers, Line);
        canvas.Children.Add(covers);
        if (border)
        {
            var red = new SolidColorBrush(BorderRed);
            red.Freeze();
            int w = area.Width + 2 * Line, h = area.Height + 2 * Line;
            foreach (var (x, y, rw, rh) in new[] { (0, 0, w, Line), (0, h - Line, w, Line), (0, 0, Line, h), (w - Line, 0, Line, h) })
            {
                var r = new Rectangle { Width = rw, Height = rh, Fill = red };
                Canvas.SetLeft(r, x);
                Canvas.SetTop(r, y);
                canvas.Children.Add(r);
            }
        }
        root.Children.Add(canvas);
        Content = root;
        SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            long ex = Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64();
            ex |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW;
            Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(ex));
            Win32.HideFromCapture(h);
            Place();
        };
    }

    /// QA: what the window draws, as big as the area and its line (Root's size in physical pixels).
    public FrameworkElement Root => root;

    public ScreenRect Bounds => new(area.X - Line, area.Y - Line, area.Width + 2 * Line, area.Height + 2 * Line);

    /// Over the area and its line, in physical pixels; the canvas counts physical pixels at the monitor's scale.
    private void Place()
    {
        IntPtr h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        var b = Bounds;
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, Win32.SWP_NOACTIVATE);
        Scale(VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    private void Scale(double s)
    {
        if (s <= 0) s = 1;
        canvas.LayoutTransform = new ScaleTransform(1 / s, 1 / s);
    }

    /// Moved onto a monitor of another scale: WPF sizes the window for that scale; put it back on the area's pixels.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Scale(newDpi.DpiScaleX);
        Dispatcher.BeginInvoke(Place);
    }

    /// The covers: each block's translation over it; none when `list` is empty.
    public void SetCovers(IReadOnlyList<(CoverBlock block, string text)> list)
    {
        covers.Children.Clear();
        foreach (var (block, text) in list)
        {
            var c = CoverBlocks.Cover(block, area.Width, area.Height);
            if (c.Width <= 0 || c.Height <= 0) continue;
            covers.Children.Add(Cover(block, text, c));
        }
    }

    public void ClearCovers() => covers.Children.Clear();

    /// How long the covers take to go (the page under them is scrolling: it must show at once) and to come back.
    private static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(120), FadeIn = TimeSpan.FromMilliseconds(180);

    private bool faded;

    /// The covers faded out (kept, and placed as SetCovers says, but not seen) or back in.
    public void FadeCovers(bool shown)
    {
        if (faded == !shown) return;
        faded = !shown;
        covers.BeginAnimation(OpacityProperty, new DoubleAnimation(shown ? 1 : 0, shown ? FadeIn : FadeOut));
    }

    /// QA: how much the covers show now (0 faded out, 1 in).
    public double CoversOpacityForQa => covers.Opacity;

    public bool CoversShown
    {
        get => covers.Visibility == Visibility.Visible;
        set => covers.Visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    /// One block's cover: its background, the translation in its text colour at the largest size up to FontPerLine × the
    /// line height that fits the cover (wrapped at its width), starting where the original's lines start; a one-line
    /// block's in the middle of the cover, as a button's label is.
    private static FrameworkElement Cover(CoverBlock block, string text, Int32Rect c)
    {
        var shown = Hangul.KeepAll(text); // Korean words stay whole when it wraps
        var fore = new SolidColorBrush(block.Fore);
        fore.Freeze();
        bool oneLine = block.Box.Height < 1.6 * block.LineHeight;
        double left = Math.Max(0, block.Box.Left - c.X), top = oneLine ? 0 : Math.Max(0, block.Box.Top - c.Y);
        var tb = new TextBlock
        {
            Text = shown,
            FontFamily = Theme.Sans,
            Foreground = fore,
            TextWrapping = TextWrapping.Wrap,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            VerticalAlignment = oneLine ? VerticalAlignment.Center : VerticalAlignment.Top,
        };
        double inner = Math.Max(1, c.Width - left);
        double room = Math.Max(1, c.Height - top);
        double size = Math.Max(MinFontPx, block.LineHeight * FontPerLine);
        while (true)
        {
            tb.FontSize = size;
            tb.LineHeight = Math.Round(size * Leading);
            tb.Measure(new Size(inner, double.PositiveInfinity));
            if (tb.DesiredSize.Height <= room || size <= MinFontPx) break;
            size = Math.Max(MinFontPx, size * ShrinkStep);
        }
        var back = new SolidColorBrush(block.Back);
        back.Freeze();
        var box = new Border
        {
            Width = c.Width,
            Height = c.Height,
            Background = back,
            Padding = new Thickness(left, top, 0, 0),
            ClipToBounds = true,
            Child = tb,
        };
        RenderOptions.SetClearTypeHint(box, ClearTypeHint.Enabled); // opaque under the text: smoothed like the screen's own
        Canvas.SetLeft(box, c.X);
        Canvas.SetTop(box, c.Y);
        return box;
    }
}
