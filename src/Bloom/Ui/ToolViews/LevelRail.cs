using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A level, 0 to 100, on a thin rail as wide as its place, filled from the left up to a pale handle. A press puts the handle
/// there and dragging moves it (Moved, every change; Settled once it is let go), and so do the arrows where it has the
/// keyboard. Without a value only the rail is there, and takes no press.
internal sealed class LevelRail : FrameworkElement, ILevelSlider, IStyled
{
    private const int Most = 100;

    /// The handle as a part of the style's: at rest, under the pointer and held.
    private const double Rest = 0.91, Over = 1.1, Held = 1.17;

    /// How high it takes a press where its place does not say, and how far the focus ring stays within that.
    private const double High = 28, RingIn = 5;

    private static SliderSize Form => StyleForm.Now.Slider;

    private readonly Palette look;
    private readonly bool accent;
    private readonly RailKnob knob;
    private readonly MotionTrack glide = new();
    private double seen; // where the handle is drawn while it glides to its level, 0 to 1
    private int? level, given; // what it shows, and what it was given last
    private bool dragging, moved, faint;

    public event Action<int>? Moved;
    public event Action? Settled;

    /// `accent`: filled with the accent, as the one level that sets all the others; else with the ink.
    public LevelRail(bool accent = false, Palette? look = null)
    {
        (this.accent, this.look) = (accent, look ?? Theme.P);
        knob = new RailKnob(this);
        Cursor = Cursors.Hand;
        IsEnabled = false;
        // which brush fills it depends on the contrast theme, and that is no change of a brush's colour
        Loaded += (_, _) =>
        {
            Theme.Changed -= InvalidateVisual;
            Theme.Changed += InvalidateVisual;
            InvalidateVisual();
        };
        Unloaded += (_, _) => Theme.Changed -= InvalidateVisual;
    }

    public void Restyle() => InvalidateVisual();

    /// Tab stops at it.
    public void TakeKeyboard() => TutorialParts.TabStop(this, Radii.Row, new Thickness(0, -RingIn, 0, -RingIn));

    /// Null: there is nothing to set. A value that comes while the handle is dragged waits until it is let go.
    public int? Value
    {
        get => level;
        set
        {
            given = value is { } to ? Math.Clamp(to, 0, Most) : null;
            if (!dragging) Show(given);
        }
    }

    int ILevelSlider.Level
    {
        get => level ?? 0;
        set => Value = value;
    }

    /// What it sets is not in effect (a muted sound): the rail without its colour.
    public bool Faint
    {
        get => faint;
        set
        {
            if (value == faint) return;
            faint = value;
            InvalidateVisual();
        }
    }

    private void Show(int? value, bool press = false)
    {
        if (value == level) return;
        if (!press) glide.Stop();
        level = value;
        IsEnabled = value is not null;
        SliderPeer.Changed(this);
        InvalidateVisual();
    }

    private void Move(int to, bool press = false)
    {
        given = to;
        if (to == level) return;
        Show(to, press);
        moved = true;
        Moved?.Invoke(to);
    }

    private void Settle()
    {
        if (!moved) return;
        moved = false;
        Settled?.Invoke();
    }

    /// There at once, by a key or a screen reader.
    private void Put(int to)
    {
        if (dragging) return;
        Move(Math.Clamp(to, 0, Most));
        Settle();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SliderPeer(this, 0, Most, () => level ?? 0, () => VolumeLevel.Words(level ?? 0), Put);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, double.IsFinite(availableSize.Height) ? Math.Min(High, availableSize.Height) : High);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var room = new Rect(0, 0, ActualWidth, ActualHeight);
        drawingContext.DrawRectangle(Brushes.Transparent, null, room); // takes the press beside the rail too
        var form = Form;
        double y = room.Height / 2, round = form.Bar / 2;
        if (room.Width < form.Along) return;
        drawingContext.DrawRoundedRectangle(look.Track, null, new Rect(0, y - round, room.Width, form.Bar), round, round);
        if (level is not { } now) return;
        double at = SliderLine.At(glide.Running ? Math.Clamp(seen, 0, 1) : now / (double)Most, room.Width, form);
        // the contrast theme's rail has the ink's colour, so what fills it is the lit one
        if (!faint) drawingContext.DrawRoundedRectangle(accent || look.ContrastTheme ? look.Mark : look.Text, null, new Rect(0, y - round, at, form.Bar), round, round);
        knob.Draw(drawingContext, look, new Point(at, y), form.Along * Rest, form.Across * Rest);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int steps = e.Key switch { Key.Right or Key.Up => 1, Key.Left or Key.Down => -1, _ => 0 };
        if (e.Handled || steps == 0 || level is not { } now || Keyboard.Modifiers != ModifierKeys.None) return;
        Put(now + steps * VolumeLevel.Step);
        e.Handled = true;
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (!dragging) knob.Grow(Over);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!dragging) knob.Grow(1);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        dragging = CaptureMouse();
        if (dragging) knob.Grow(Held);
        Follow(e, press: true);
        if (!dragging) Settle(); // without the capture no release would end it
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging && e.LeftButton == MouseButtonState.Pressed) Follow(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        e.Handled = true; // the row under it is not pressed
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        dragging = false;
        knob.Grow(IsMouseOver ? Over : 1);
        Show(given);
        Settle();
    }

    private void Follow(MouseEventArgs e, bool press = false)
    {
        // a rail its view dropped while it was dragged has no place on screen: the pointer would read as its start
        if (PresentationSource.FromVisual(this) is null) return;
        int to = (int)Math.Round(SliderLine.Share(e.GetPosition(this).X, ActualWidth, Form) * Most);
        if (press && level is { } was && was != to && Motion.Moves)
        {
            double from = glide.Running ? seen : was / (double)Most, end = to / (double)Most;
            seen = from;
            glide.Settle(this, from - end, offset =>
            {
                seen = end + offset;
                InvalidateVisual();
            }, Motion.Quick);
        }
        else if (glide.Running)
        {
            glide.Stop();
            InvalidateVisual();
        }
        Move(to, press);
    }
}
