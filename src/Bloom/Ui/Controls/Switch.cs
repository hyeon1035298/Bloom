using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The switch keeps its style's track and its own hit box while the knob stretches inside it.
internal sealed class Switch : SmoothBorder
{
    private const double Stretch = 5;
    private readonly RectangleGeometry knob = new();
    private readonly MotionTrack glide = new(), fade = new();
    private readonly SolidColorBrush track = new(), thumb = new();
    private Brush ink = Brushes.Transparent;
    private FrameworkElement? host;
    private bool on, held, over;
    private Action? press;

    /// Only a working switch needs a peer. A switch drawn on a button or in a preview is part of its host.
    public void Bind(string name, Action toggle)
    {
        press = toggle;
        AutomationProperties.SetName(this, name);
    }

    protected override AutomationPeer? OnCreateAutomationPeer() =>
        press is null ? base.OnCreateAutomationPeer() : new InvokeBorder.Peer(this, press, () => On);

    private static StyleSwitch Form => StyleForm.Now.Switch;

    public static double Wide => Form.Wide;

    public Switch(bool value)
    {
        Role = () => new CornerRadius(Form.Corner);
        VerticalAlignment = VerticalAlignment.Center;
        on = value;
        Restyle();
        Loaded += (_, _) => Listen(PressTarget());
        Unloaded += (_, _) => Listen(null);
        IsVisibleChanged += Cancel;
        IsEnabledChanged += Cancel;
    }

    // A switch that owns its click must not react to a neighbouring action on the same row.
    // Otherwise follow the whole target, including the padding of a SwitchKey.
    private FrameworkElement PressTarget()
    {
        if (Parent is Grid { Parent: Row row } grid && row.Cells == grid) return row;
        for (DependencyObject? p = VisualTreeHelper.GetParent(this); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ThumbRow or SwitchKey or PickerToggle or PickerRow or InvokeBorder { IsOn: not null }) return (FrameworkElement)p;
            if (p is Row or InvokeBorder or Window) break;
        }
        return this;
    }

    private void Listen(FrameworkElement? next)
    {
        if (host == next) return;
        if (host is not null)
        {
            host.PreviewMouseLeftButtonDown -= Down;
            host.PreviewMouseLeftButtonUp -= Up;
            host.MouseEnter -= Enter;
            host.MouseLeave -= Leave;
            host.LostMouseCapture -= Leave;
            Theme.Changed -= Repaint;
            Reset();
        }
        host = next;
        if (host is null) return;
        host.PreviewMouseLeftButtonDown += Down;
        host.PreviewMouseLeftButtonUp += Up;
        host.MouseEnter += Enter;
        host.MouseLeave += Leave;
        host.LostMouseCapture += Leave;
        Theme.Changed += Repaint;
    }

    private void Repaint()
    {
        Paint(false);
        if (Theme.P.ContrastTheme) Place(false);
    }

    private void Enter(object sender, MouseEventArgs e)
    {
        if (!IsEnabled || over) return;
        over = true;
        Paint(true);
    }

    private void Leave(object sender, MouseEventArgs e)
    {
        if (held) Up(sender, e);
        if (!over) return;
        over = false;
        Paint(true);
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        if (!IsEnabled || held) return;
        held = true;
        Motion.Changed += MotionChanged;
        Place(true);
    }

    private void MotionChanged(object? sender, EventArgs e)
    {
        if (!Motion.Moves) Place(false);
    }

    private void Up(object sender, MouseEventArgs e)
    {
        if (!held) return;
        held = false;
        Motion.Changed -= MotionChanged;
        Place(true);
    }

    private void Cancel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsEnabled || !IsVisible) Reset();
    }

    private void Reset()
    {
        if (held) Motion.Changed -= MotionChanged;
        held = over = false;
        Paint(false);
        Place(false);
    }

    public override void Restyle()
    {
        base.Restyle();
        var form = Form;
        (Width, Height) = (form.Wide, form.Tall);
        knob.RadiusX = knob.RadiusY = form.KnobCorner;
        Paint(false);
        Place(false);
    }

    public bool On
    {
        get => on;
        set
        {
            if (value == on) return;
            on = value;
            bool animate = IsLoaded && Motion.ByPointer;
            Paint(animate);
            Place(animate);
            if (press is not null) InvokeBorder.Toggled(this, value);
        }
    }

    private void Paint(bool animate)
    {
        var p = Theme.P;
        var ground = on ? p.Mark : p.Off;
        var color = on ? p.MarkInk : p.Knob;
        bool hover = over && !p.ContrastTheme;
        Color end = ground.Color;
        if (hover) end.A = (byte)Math.Clamp(end.A + (on ? -25 : 15), 0, 255);

        void Settle()
        {
            if (hover) track.Color = end;
            Background = hover ? track : ground;
            ink = color;
            InvalidateVisual();
        }

        fade.Stop();
        if (!animate || p.ContrastTheme || !Motion.Fades || Background is not SolidColorBrush current || ink is not SolidColorBrush currentInk)
        {
            Settle();
            return;
        }
        Color before = current.Color, beforeInk = currentInk.Color;
        Background = track;
        ink = thumb;
        InvalidateVisual();
        fade.Play(this, ControlMotion.FillMs, t =>
        {
            double amount = ControlMotion.Fill(t);
            track.Color = ControlMotion.Mix(before, end, amount);
            thumb.Color = ControlMotion.Mix(beforeInk, color.Color, amount);
        }, Settle, fade: true);
    }

    // Replacing a move samples the rectangle actually on screen, not the preceding destination.
    private void Place(bool animate)
    {
        var form = Form;
        bool move = animate && Motion.Moves && !Theme.P.ContrastTheme;
        double width = form.KnobWide + (move && held ? Stretch : 0);
        double x = on ? form.Wide - form.Inset - width : form.Inset;
        var from = knob.Rect;
        var to = new Rect(x, form.Inset, width, form.KnobTall);
        glide.Stop();
        if (!move || from == to)
        {
            knob.Rect = to;
            return;
        }
        double duration = from.X == x ? ControlMotion.StretchMs : ControlMotion.TravelMs;
        glide.Play(this, duration, t => knob.Rect = ControlMotion.Thumb(from, to, t * duration));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Theme.P.ContrastTheme && !on)
            dc.DrawGeometry(null, new Pen(Theme.P.Text, 1), Stroke(RenderSize, CornerRadius, 1));
        if (!Theme.P.ContrastTheme && (!on || !Theme.P.Dark))
        {
            dc.PushOpacity(.16);
            dc.PushTransform(new TranslateTransform(0, 1));
            dc.DrawGeometry(Theme.P.KnobShade, null, knob);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawGeometry(ink, null, knob);
    }
}
