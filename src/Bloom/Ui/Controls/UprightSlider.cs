using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A level, 0 to 100, on an upright line as high as its place and filled from the foot (SliderLine). A press puts the
/// handle there and dragging moves it (Moved, every change; Settled once it is let go), and so do ↑ ↓ where it has the
/// keyboard. Without a value only the line is there, and takes no press.
internal sealed class UprightSlider : FrameworkElement, ILevelSlider, IStyled
{
    private const int Most = 100;

    /// How far within its box the focus ring stays at the sides and at the ends, as the line is much thinner than what takes
    /// a press.
    private const double RingSide = 12, RingEnd = 4;

    private static SliderSize Form => StyleForm.Now.Slider;

    private readonly bool home;
    private int? level, given; // what it shows, and what it was given last
    private bool dragging, moved, faint;
    private Point entered; // where the pointer came onto it, in its window
    private bool pointed; // the pointer has moved on it since
    private SliderSeek? seek;
    private readonly LiquidThumb thumb;

    public event Action<int>? Moved;
    public event Action? Settled;

    /// `home`: on the home, where its handle has the colour of its value and the wheel moves it too.
    public UprightSlider(bool home = false)
    {
        this.home = home;
        Cursor = Cursors.Hand;
        IsEnabled = false;
        thumb = new LiquidThumb(this);
    }

    public void Restyle() => thumb.Restyle();

    /// Tab stops at it.
    public void TakeKeyboard() => TutorialParts.TabStop(this, Radii.Row, new Thickness(-RingSide, -RingEnd, -RingSide, -RingEnd));

    /// Null: there is nothing to set. A value that comes while the handle is dragged waits until it is let go.
    public int? Value
    {
        get => level;
        set
        {
            given = value;
            if (!dragging) Show(value);
        }
    }

    int ILevelSlider.Level
    {
        get => level ?? 0;
        set => Value = value;
    }

    /// What it sets is not in effect (a muted sound): the line without its colour.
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
        if (!press) seek?.Stop();
        if (level is { } was && value is { } now) thumb.Follow(Along(now) - Along(was), press);
        level = value;
        IsEnabled = value is not null;
        thumb.Refresh();
        SliderPeer.Changed(this);
        InvalidateVisual();
    }

    private double Along(int value) => SliderLine.At(value / (double)Most, ActualHeight, Form);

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
        Move(to);
        Settle();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SliderPeer(this, 0, Most, () => level ?? 0, () => VolumeLevel.Words(level ?? 0), Put);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var p = Theme.P;
        var room = new Rect(0, 0, ActualWidth, ActualHeight);
        drawingContext.DrawRectangle(Brushes.Transparent, null, room); // takes the press beside the line too
        if (level is { } at)
        {
            var fill = faint ? p.Track : p.Mark;
            var handle = faint ? p.TextFaint : home ? p.Mark : p.Text;
            if (UiStyle.Lit) thumb.Draw(drawingContext, room, true, at / (double)Most, Form, fill, p.Track, handle, p);
            else if (seek is { Moving: true }) seek.Draw(drawingContext, room, true, at / (double)Most, Form, fill, p.Track, handle);
            else SliderLine.Draw(drawingContext, room, true, at / (double)Most, Form, fill, p.Track, handle);
        }
        else SliderLine.Off(drawingContext, room, true, Form, p.Track);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int steps = e.Key switch { Key.Up => 1, Key.Down => -1, _ => 0 };
        if (e.Handled || steps == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = Step(steps);
    }

    private bool Step(int steps)
    {
        if (level is not { } now) return false;
        Put(Math.Clamp(now + steps * VolumeLevel.Step, 0, Most));
        return true;
    }

    private Point InWindow(MouseEventArgs e) => e.GetPosition(Window.GetWindow(this));

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        (entered, pointed) = (InWindow(e), false);
        thumb.Refresh();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        thumb.Refresh();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        thumb.Keyed = !Motion.ByPointer;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        thumb.Keyed = false;
    }

    /// A step for each notch, but not where the page was scrolled until the line came under a pointer that stood still.
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (home && pointed && !dragging && e.Delta != 0) e.Handled = Step(Math.Sign(e.Delta));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        dragging = CaptureMouse();
        thumb.Held = dragging;
        Follow(e, press: true);
        if (!dragging) Settle(); // without the capture no release would end it
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging && e.LeftButton == MouseButtonState.Pressed) Follow(e);
        else if (home && !pointed) pointed = InWindow(e) != entered;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        e.Handled = true; // the row under it is not pressed
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        dragging = false;
        thumb.Held = false;
        Show(given);
        Settle();
    }

    private void Follow(MouseEventArgs e, bool press = false)
    {
        // a slider its view dropped while it was dragged has no place on screen: the pointer would read as its end
        if (PresentationSource.FromVisual(this) is null) return;
        int to = (int)Math.Round(SliderLine.Share(ActualHeight - e.GetPosition(this).Y, ActualHeight, Form) * Most);
        int? prior = level;
        if (!press && seek is { Moving: true })
        {
            seek.Stop();
            InvalidateVisual();
        }
        Move(to, press);
        if (press && prior is { } was && was != to && Motion.Moves && !UiStyle.Lit)
            (seek ??= new SliderSeek()).Press(this, was / (double)Most, to / (double)Most);
    }
}
