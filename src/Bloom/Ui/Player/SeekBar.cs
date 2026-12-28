using System;
using System.Windows;

namespace Bloom.Ui;

/// The song's position along a line (GaugeBar), higher than the line for the press.
internal sealed class SeekBar : SeekGauge
{
    public const double High = 24;

    public SeekBar(Palette look) : base(new GaugeBar { VerticalAlignment = VerticalAlignment.Center, Fill = look.Accent, Empty = look.Track }, Radii.Row) => Height = High;

    protected override double At(Point point, double? before) => ActualWidth <= 0 ? 0 : Math.Clamp(point.X / ActualWidth, 0, 1);
}
