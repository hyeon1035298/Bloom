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
    private readonly PointerLeave leave;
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
    public Transform? Scale => held || depth > 0 ? scale : null;

    private ButtonPress(SmoothBorder plate, SmoothBorder seen)
    {
        (this.plate, this.seen) = (plate, seen);
        plate.MouseEnter += Enter;
        leave = PointerLeave.Watch(plate, () => held, Leave);
        plate.MouseLeftButtonDown += Down;
        plate.MouseLeftButtonUp += Up;
        plate.LostMouseCapture += (_, _) => Release();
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
        if (tileIcon is not null and not InkGlyph and not InkText && tileIcon.RenderTransform.Value.IsIdentity)
        {
            tileIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            tileIcon.RenderTransform = press.icon = new ScaleTransform();
        }
        return press;
    }

    private void Enter(object sender, MouseEventArgs e)
    {
        if (!plate.IsEnabled) return;
        if (held) return; // told the pointer left while it had not (PointerLeave): the press goes on, lit as it was
        if (back?.Running != true) Rest();
        light?.Invoke(true);
    }

    private void Leave()
    {
        var from = Face ?? seen.Background;
        light?.Invoke(false);
        Return(from);
    }

    private void Cancel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (plate.IsEnabled && plate.IsVisible) return;
        if (plate.IsMouseOver || leave.Away) light?.Invoke(false);
        Rest();
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        if (!plate.IsEnabled) return;
        if (Click is not null) e.Handled = true;
        if (held) return;
        held = true;
        back?.Stop();
        Face = null;
        if (seen.Background is SolidColorBrush ground && !palette.ContrastTheme)
        {
            face ??= new SolidColorBrush();
            face.Color = palette.Pressed(ground);
            Face = face;
        }
        if (Motion.Moves && !palette.ContrastTheme)
        {
            double from = depth;
            back ??= new MotionTrack();
            back.Play(seen, ControlMotion.PressMs, t => Give(Motion.Moves ? ControlMotion.Between(from, 1, ControlMotion.Ease(t)) : 0));
        }
        else Give(0);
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
        back?.Stop();
        var start = from as SolidColorBrush;
        bool tint = start is not null && seen.Background is SolidColorBrush end && start.Color != end.Color;
        if ((!tint && depth == 0) || !Motion.Fades || palette.ContrastTheme)
        {
            Rest();
            return;
        }
        double by = depth;
        Color was = start?.Color ?? default;
        Face = tint ? face ??= new SolidColorBrush() : null;
        seen.InvalidateVisual();
        back ??= new MotionTrack();
        back.Play(seen, ControlMotion.PressMs, t =>
        {
            double amount = ControlMotion.Ease(t);
            Give(Motion.Moves ? by * (1 - amount) : 0);
            // A click can toggle the button or select the containing row during this return.
            if (Face is SolidColorBrush surface && seen.Background is SolidColorBrush current)
                surface.Color = ControlMotion.Mix(was, current.Color, amount);
        }, Rest, fade: true);
    }

    private void Give(double amount)
    {
        depth = amount;
        if (amount == 0 && scale is null && !held) return;
        scale ??= new ScaleTransform();
        double x = seen.ActualWidth / 2, y = seen.ActualHeight / 2;
        scale.CenterX = x;
        scale.CenterY = y;
        double k = ControlMotion.Between(1, ControlMotion.PressScale, amount);
        scale.ScaleX = scale.ScaleY = k;
        if (icon is not null) icon.ScaleX = icon.ScaleY = k;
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
