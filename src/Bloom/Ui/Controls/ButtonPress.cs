using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A button gives under the pointer, not under its words. Only the plate and an optional tile icon move.
/// A row or a drag handle may already own the click; TakePointer uses the same press to invoke a plain button.
internal sealed class ButtonPress
{
    private readonly SmoothBorder plate, seen;
    private MotionTrack? back;
    private ScaleTransform? scale;
    private SolidColorBrush? face;
    private ScaleTransform? icon;
    private double depth;
    private bool held;
    private Action<bool>? light;
    private Palette palette = Theme.P;

    public Action? Click { get; set; }
    public Brush? Face { get; private set; }
    public Transform? Scale => depth > 0 ? scale : null;

    private ButtonPress(SmoothBorder plate, SmoothBorder seen)
    {
        (this.plate, this.seen) = (plate, seen);
        plate.MouseEnter += Enter;
        plate.MouseLeave += Leave;
        plate.MouseLeftButtonDown += Down;
        plate.MouseLeftButtonUp += Up;
        plate.IsEnabledChanged += Cancel;
        plate.IsVisibleChanged += Cancel;
    }

    /// `plane`: what of it is seen and goes down, where it takes a press on more than that.
    public static ButtonPress On(SmoothBorder plate, Action<bool>? light = null, FrameworkElement? tileIcon = null, Palette? look = null, SmoothBorder? plane = null)
    {
        var seen = plane ?? plate;
        var press = seen.PressLook ??= new ButtonPress(plate, seen);
        if (light is not null) press.light = light;
        if (look is not null) press.palette = look;
        if (tileIcon is not null && tileIcon.RenderTransform.Value.IsIdentity)
        {
            tileIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            tileIcon.RenderTransform = press.icon = new ScaleTransform();
        }
        return press;
    }

    private void Enter(object sender, MouseEventArgs e)
    {
        if (!plate.IsEnabled) return;
        Rest();
        light?.Invoke(true);
    }

    private void Leave(object sender, MouseEventArgs e)
    {
        var from = Face ?? seen.Background;
        light?.Invoke(false);
        Return(from);
    }

    private void Cancel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (plate.IsEnabled && plate.IsVisible) return;
        if (plate.IsMouseOver) light?.Invoke(false);
        Rest();
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        if (!plate.IsEnabled) return;
        if (Click is not null) e.Handled = true;
        if (held) return;
        held = true;
        back?.Stop();
        if (seen.Background is SolidColorBrush ground && !palette.ContrastTheme)
        {
            face ??= new SolidColorBrush();
            face.Color = palette.Pressed(ground);
            Face = face;
        }
        Give(Motion.Moves ? 1 : 0);
        seen.InvalidateVisual();
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (Click is not null) e.Handled = true;
        if (!held) return;
        Release();
        Click?.Invoke();
    }

    public void Release()
    {
        if (held) Return(Face);
    }

    private void Return(Brush? from)
    {
        held = false;
        if (from is not SolidColorBrush start || seen.Background is not SolidColorBrush end ||
            (depth == 0 && start.Color == end.Color) || !Motion.Fades)
        {
            Rest();
            return;
        }
        double by = depth;
        Color was = start.Color;
        Face = face ??= new SolidColorBrush();
        seen.InvalidateVisual();
        back ??= new MotionTrack();
        back.Play(seen, Motion.QuickMs, t =>
        {
            double left = 1 - Motion.Out(t);
            Give(Motion.Moves ? by * left : 0);
            face.Color = Mix(end.Color, was, left);
        }, Rest, fade: true);
    }

    // Interpolate the ink, not the RGB of a fully transparent brush.
    private static Color Mix(Color to, Color from, double left)
    {
        double a = to.A * (1 - left), b = from.A * left;
        if (a + b == 0) return to;
        byte Channel(byte x, byte y) => (byte)Math.Round((a * x + b * y) / (a + b));
        return Color.FromArgb((byte)Math.Round(a + b), Channel(to.R, from.R), Channel(to.G, from.G), Channel(to.B, from.B));
    }

    private void Give(double amount)
    {
        depth = amount;
        if (amount == 0 && scale is null) return;
        scale ??= new ScaleTransform();
        double x = seen.ActualWidth / 2, y = seen.ActualHeight / 2;
        scale.CenterX = x;
        scale.CenterY = y;
        scale.ScaleX = 1 - Motion.Give * amount / Math.Max(1, x);
        scale.ScaleY = 1 - Motion.Give * amount / Math.Max(1, y);
        if (icon is not null) icon.ScaleX = icon.ScaleY = 1 - 0.06 * amount;
    }

    private void Rest()
    {
        held = false;
        back?.Stop();
        if (Face is null && depth == 0) return;
        Face = null;
        Give(0);
        seen.InvalidateVisual();
    }
}
