using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The song's position round its cover (DialGauge), clockwise from the top. Only the band the gauge is drawn on takes a press,
/// and a handle shows there under the pointer.
internal sealed class SeekRing : SeekGauge
{
    /// The band: as far into the circle, and out of it.
    private const double Inward = 18, Outward = 6;

    private readonly DialGauge dial;

    public SeekRing(Palette look) : this(new DialGauge { Fill = look.Accent, Empty = look.Track })
    {
    }

    private SeekRing(DialGauge dial) : base(dial, new CornerRadius(Radii.Capsule))
    {
        this.dial = dial;
        MouseEnter += (_, _) => dial.Handle = IsEnabled;
        MouseLeave += (_, _) => dial.Handle = Dragging;
        LostMouseCapture += (_, _) => dial.Handle = IsMouseOver && IsEnabled;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        double from = (hitTestParameters.HitPoint - Middle).Length, edge = ActualWidth / 2;
        return from >= edge - Inward && from <= edge + Outward ? base.HitTestCore(hitTestParameters) : null;
    }

    private Point Middle => new(ActualWidth / 2, ActualHeight / 2);

    /// A drag that goes past the top stays at the end it came to: the start and the end of a song are one point there.
    protected override double At(Point point, double? before) => Along(point - Middle, before);

    internal static double Along(Vector to, double? before)
    {
        double share = Math.Atan2(to.X, -to.Y) / (2 * Math.PI);
        if (share < 0) share += 1;
        return before is not { } was ? share : share - was > 0.5 ? 0 : was - share > 0.5 ? 1 : share;
    }
}
