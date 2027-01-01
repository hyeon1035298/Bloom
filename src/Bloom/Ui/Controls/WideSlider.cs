using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A whole number along a line as wide as its place (the volume; SliderLine). A press puts the handle there and dragging
/// moves it (Moved, every change; Settled once it is let go).
internal sealed class WideSlider : FrameworkElement, ILevelSlider, IStyled
{
    private const double MarkWide = 2, MarkTall = 14;

    private readonly SliderSize? given;
    private readonly Palette? look;
    private readonly int min, max;
    private int level;
    private int? mark;
    private bool dragging, moved;
    private SliderSeek? seek;
    private readonly LiquidThumb thumb;

    public event Action<int>? Moved;
    public event Action? Settled;

    /// `size`: the style's own when none is given. `look`: the palette of a ground of its own.
    public WideSlider(int value, SliderSize? size = null, int min = 0, int max = 100, Palette? look = null)
    {
        given = size;
        this.look = look;
        (this.min, this.max) = (min, max);
        level = Math.Clamp(value, min, max);
        Height = Form.Across;
        Cursor = Cursors.Hand;
        thumb = new LiquidThumb(this);
        IsEnabledChanged += (_, _) => thumb.Restyle();
    }

    private SliderSize Form => given ?? StyleForm.Now.Slider;

    public void Restyle() => thumb.Restyle();

    public int Value
    {
        get => level;
        set => Move(value, false);
    }

    private void Move(int value, bool byHand, bool press = false)
    {
        int to = Math.Clamp(value, min, max);
        if (to == level) return;
        if (!press) seek?.Stop();
        thumb.Follow(SliderLine.At(ShareOf(to), ActualWidth, Form) - SliderLine.At(ShareOf(level), ActualWidth, Form), press);
        level = to;
        InvalidateVisual();
        if (byHand) Moved?.Invoke(level); // the host may supply the words for the new value
        SliderPeer.Changed(this);
    }

    int ILevelSlider.Level
    {
        get => Value;
        set => Value = value;
    }

    /// A thin upright mark on the line at this value (where a reading is now, beside the value being set).
    public int? Mark
    {
        set
        {
            mark = value;
            InvalidateVisual();
        }
    }

    /// Its value in words where it is shown as something else than the level itself.
    public Func<string>? Says { get; init; }

    protected override AutomationPeer OnCreateAutomationPeer() => new SliderPeer(this, min, max, () => level, () => Says?.Invoke() ?? VolumeLevel.Words(level), v =>
    {
        Move(v, true);
        Settled?.Invoke();
    });

    private double ShareOf(int value) => (Math.Clamp(value, min, max) - min) / (double)Math.Max(1, max - min);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var p = look ?? Theme.P;
        var room = new Rect(0, 0, ActualWidth, ActualHeight);
        drawingContext.DrawRectangle(Brushes.Transparent, null, room); // takes the press beside the line too
        if (IsEnabled && UiStyle.Lit) thumb.Draw(drawingContext, room, false, ShareOf(level), Form, p.Mark, p.Track, p.Text, p);
        else if (IsEnabled && seek is { Moving: true }) seek.Draw(drawingContext, room, false, ShareOf(level), Form, p.Mark, p.Track, p.Text);
        else if (IsEnabled) SliderLine.Draw(drawingContext, room, false, ShareOf(level), Form, p.Mark, p.Track, p.Text);
        else SliderLine.Off(drawingContext, room, false, Form, p.Track);
        if (mark is not { } at) return;
        double x = SliderLine.At(ShareOf(at), ActualWidth, Form);
        drawingContext.DrawRoundedRectangle(p.TextDim, null, new Rect(x - MarkWide / 2, (ActualHeight - MarkTall) / 2, MarkWide, MarkTall), MarkWide / 2, MarkWide / 2);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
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

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        moved = false;
        dragging = CaptureMouse();
        thumb.Held = dragging;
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
        e.Handled = true; // the card under it is not pressed
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        dragging = false;
        thumb.Held = false;
        Settle();
    }

    private void Settle()
    {
        if (!moved) return;
        moved = false;
        Settled?.Invoke();
    }

    private void Follow(MouseEventArgs e, bool press = false)
    {
        // a slider its view dropped while it was dragged has no place on screen: the pointer would read as its start
        if (PresentationSource.FromVisual(this) is null) return;
        int next = min + (int)Math.Round(SliderLine.Share(e.GetPosition(this).X, ActualWidth, Form) * (max - min));
        if (!press && seek is { Moving: true })
        {
            seek.Stop();
            InvalidateVisual();
        }
        if (level == next) return;
        int was = level;
        moved = true;
        Move(next, true, press);
        if (press && Motion.Moves && !UiStyle.Lit) (seek ??= new SliderSeek()).Press(this, ShareOf(was), ShareOf(level));
    }
}
