using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A block dragged out of the launcher in 홈 편집: its picture under the mouse, gone red, with a bin in the middle of it.
/// Let go there the block leaves the home (Launcher.HomeThrow.cs). It is a window of its own, as the launcher's ends at
/// its edge, and takes neither the mouse nor the keyboard from it.
internal sealed class HomeThrow : Window
{
    /// The picture is drawn smaller than the block, by no more than `Least`; a wide block shows its left end, a low one
    /// has room for the bin.
    private const double WideMost = 380, LowLeast = 84, Least = 0.6;

    /// The bin's disc and its sign, and the room round the picture for its shadow.
    private const double Disc = 52, Sign = 22, Around = 28;

    /// How much of the red lies over the picture: what it is of is still to be read.
    private const double Red = 0.62;

    /// The mouse keeps this far from the picture's edges.
    private const double Inside = 18;

    private const int InMs = 130, AwayMs = 170;

    /// How small the picture gets as it is thrown away.
    private const double AwayTo = 0.55;

    private readonly Grid all = new();
    private readonly ScaleTransform size = new(1, 1);
    private readonly Point grab;
    private bool going;

    /// `picture`: the block as it was, `block` large, taken at `at` of it.
    public HomeThrow(Window owner, BitmapSource picture, Size block, Point at)
    {
        double scale = Math.Clamp(WideMost / block.Width, Least, 1);
        double wide = Math.Min(block.Width * scale, WideMost), high = Math.Max(block.Height * scale, LowLeast);
        grab = new Point(Math.Clamp(at.X * scale, Inside, wide - Inside), Math.Clamp(at.Y * scale, Inside, high - Inside));

        Owner = owner; // over the launcher, which is over everything
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = IsHitTestVisible = false;
        Left = Top = -32000; // until Follow says where

        var corner = Radii.Card;
        var plate = new SmoothBorder { Background = Theme.P.Lifted, CornerRadius = corner };
        plate.Lift(22, 5, 0.35);
        var shown = new Border
        {
            CornerRadius = corner,
            Background = new ImageBrush(picture) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, wide / scale, high / scale) },
        };
        var red = new Border { CornerRadius = corner, Background = Theme.P.DangerFill, Opacity = Red };
        var bin = new SmoothBorder
        {
            Width = Disc,
            Height = Disc,
            CornerRadius = new CornerRadius(Disc / 2),
            Background = Theme.P.DangerFill,
            Child = Theme.Glyph(G.Delete, Sign, Theme.P.DangerInk),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        bin.Lift(14, 3, 0.3);
        (all.Width, all.Height, all.Margin) = (wide, high, new Thickness(Around));
        foreach (var part in new UIElement[] { plate, shown, red, bin }) all.Children.Add(part);
        (all.RenderTransformOrigin, all.RenderTransform) = (new Point(grab.X / wide, grab.Y / high), size); // it goes to the mouse
        Content = new Border { Child = all, LayoutTransform = Theme.Zoom };

        if (Motion.Fades) red.BeginAnimation(OpacityProperty, Ease(0, Red, InMs));
        if (Motion.Moves)
        {
            var grow = new ScaleTransform(1, 1);
            (bin.RenderTransformOrigin, bin.RenderTransform) = (new Point(0.5, 0.5), grow);
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(AwayTo, 1, InMs));
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(AwayTo, 1, InMs));
        }
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            IntPtr h = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLongPtr(h, Win32.GWL_EXSTYLE, new IntPtr(Win32.GetWindowLongPtr(h, Win32.GWL_EXSTYLE).ToInt64() | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_NOACTIVATE));
        };
    }

    /// The picture with the mouse at `mouse` (screen pixels).
    public void Follow(Point mouse)
    {
        IntPtr h = new WindowInteropHelper(this).EnsureHandle();
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale;
        Win32.SetWindowPos(h, IntPtr.Zero, (int)Math.Round(mouse.X - (Around + grab.X) * k), (int)Math.Round(mouse.Y - (Around + grab.Y) * k), 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        if (!IsVisible) Show();
    }

    /// Let go: it shrinks to the mouse, and is gone.
    public void Away()
    {
        going = true;
        if (!Motion.Fades)
        {
            Close();
            return;
        }
        if (Motion.Moves)
        {
            size.BeginAnimation(ScaleTransform.ScaleXProperty, Ease(1, AwayTo, AwayMs));
            size.BeginAnimation(ScaleTransform.ScaleYProperty, Ease(1, AwayTo, AwayMs));
        }
        var fade = Ease(1, 0, AwayMs);
        fade.Completed += (_, _) => Close();
        all.BeginAnimation(OpacityProperty, fade);
    }

    /// Back over the home, or given up: gone at once, but for one that is on its way already (Away).
    public void Leave()
    {
        if (!going) Close();
    }

    private static DoubleAnimation Ease(double from, double to, int ms) =>
        Motion.Paced(new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
}
