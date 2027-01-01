using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The handle where the song is on its rail (SeekBar). On a line it is always there; a ruler shows it only while it is `Hot`,
/// as its strokes say where that is.
internal sealed class SeekKnob : Gauge
{
    private const double Size = 11, Over = 1.15;

    private readonly Palette look;
    private readonly RailKnob knob;
    private bool hot;

    public SeekKnob(Palette look)
    {
        this.look = look;
        knob = new RailKnob(this);
    }

    /// The pointer is on the rail, holds it, or the keyboard is there.
    public bool Hot
    {
        set
        {
            if (value == hot) return;
            hot = value;
            knob.Grow(value ? Over : 1);
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!IsEnabled || (!hot && GaugeShapes.Now == GaugeShape.Ruler)) return;
        knob.Draw(drawingContext, look, new Point(Share * ActualWidth, ActualHeight / 2), Size, Size);
    }
}
