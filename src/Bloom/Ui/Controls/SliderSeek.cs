using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A press sets the value immediately. Only the picture of the handle and the two ends of the line catch up.
/// A drag, a key or a reading from elsewhere takes over at once.
internal sealed class SliderSeek
{
    private readonly MotionTrack track = new();
    private readonly TranslateTransform shift = new();
    private readonly RectangleGeometry before = new(), after = new();
    private double along;
    private Action? draw;

    public void Press(FrameworkElement owner, double was, double now)
    {
        double from = track.Running ? along : was;
        track.Settle(owner, from - now, offset =>
        {
            along = now + offset;
            draw?.Invoke();
            if (!track.Running && draw is not null)
            {
                draw = null;
                owner.InvalidateVisual(); // back to the line's own round ends
            }
        }, Motion.Quick);
    }

    public void Stop()
    {
        if (!track.Running) return;
        track.Stop();
        draw = null;
    }

    public bool Moving => track.Running;

    public void Draw(DrawingContext dc, Rect room, bool upright, double to, SliderSize size, Brush fill, Brush rest, Brush handle)
    {
        double length = upright ? room.Height : room.Width;
        double end = SliderLine.At(to, length, size), gap = size.Along / 2 + size.Gap;
        draw = () =>
        {
            double at = SliderLine.At(Math.Clamp(along, 0, 1), length, size);
            double low = Math.Max(0, at - gap), high = Math.Min(length, at + gap);
            before.Rect = upright ? new Rect(0, length - low, room.Width, low) : new Rect(0, 0, low, room.Height);
            after.Rect = upright ? new Rect(0, 0, room.Width, length - high) : new Rect(high, 0, length - high, room.Height);
            if (upright) shift.Y = end - at;
            else shift.X = at - end;
        };
        draw();
        dc.PushClip(before);
        SliderLine.Off(dc, room, upright, size, fill);
        dc.Pop();
        dc.PushClip(after);
        SliderLine.Off(dc, room, upright, size, rest);
        dc.Pop();
        dc.PushTransform(shift);
        SliderLine.Handle(dc, room, upright, end, size, handle);
        dc.Pop();
    }
}
