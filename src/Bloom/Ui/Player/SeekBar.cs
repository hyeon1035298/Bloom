using System;
using System.Windows;

namespace Bloom.Ui;

/// The song's position along a thin rail in the shape picked for gauges (GaugeBar), with a handle where it is; higher than
/// the rail for the press.
internal sealed class SeekBar : SeekGauge
{
    public const double High = 24;

    private readonly Palette look;
    private readonly GaugeBar rail;
    private readonly SeekKnob knob;

    public SeekBar(Palette look) : this(look, new GaugeBar { VerticalAlignment = VerticalAlignment.Center, Empty = look.Track })
    {
    }

    private SeekBar(Palette look, GaugeBar rail) : base(rail, Radii.Row)
    {
        (this.look, this.rail) = (look, rail);
        Children.Add(knob = new SeekKnob(look));
        Height = High;
        Ink();
    }

    /// The contrast theme's rail has the ink's colour, so what fills it is the lit one. Asked again as the theme changes.
    public void Ink() => rail.Fill = look.ContrastTheme ? look.Mark : look.Text;

    protected override double At(Point point, double? before) => ActualWidth <= 0 ? 0 : Math.Clamp(point.X / ActualWidth, 0, 1);

    protected override void Paint()
    {
        base.Paint();
        knob.Share = Value;
    }

    protected override void Touched() => knob.Hot = IsEnabled && (IsMouseOver || Dragging || IsKeyboardFocused);
}
