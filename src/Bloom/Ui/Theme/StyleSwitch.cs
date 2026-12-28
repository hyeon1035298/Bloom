namespace Bloom.Ui;

/// A style's switch, in dip: its track, and the knob, as tall as `Inset` from the track's edges leaves it.
internal sealed record StyleSwitch(double Wide, double Tall, double Corner, double Inset, double KnobWide, double KnobCorner)
{
    public double KnobTall => Tall - 2 * Inset;
}
