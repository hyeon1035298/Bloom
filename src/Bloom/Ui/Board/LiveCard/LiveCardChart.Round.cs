using System.Windows;
using System.Windows.Media;
using Bloom.Board.Charts;

namespace Bloom.Ui.Board;

/// The charts that are one part of a whole or rings: pie, single stacked bar and radial bar, each with its rows of values.
internal sealed partial class LiveCardChart
{
    /// A slice this close to a full turn is drawn as a whole circle (an arc cannot start and end at one point).
    private const double FullTurn = 360, TurnTolerance = 1e-6;

    private void DrawPie(DrawingContext dc, PieChartPlan p, LiveCardChartInk ink)
    {
        var gap = p.SliceGap > 0 ? new Pen(ink.Ground, p.SliceGap) { LineJoin = PenLineJoin.Round } : null;
        foreach (var slice in p.Slices)
        {
            var shape = Sector(p, slice);
            dc.DrawGeometry(ink.Of(slice.ColorIndex), gap, shape);
            Tip(shape, SliceName(slice), slice.ValueText + "  " + slice.PercentText);
        }
        foreach (var row in p.Rows)
        {
            string label = row.IsOther ? Tr("기타", "Other") : row.Label;
            DrawRow(dc, row.X, row.Y, row.Width, row.Height, row.ColorIndex, label, row.ValueText, row.PercentText, ink);
        }
    }

    /// The name of a slice: the written label, or the word for the slices folded into one.
    private static string SliceName(PieSlice slice) => slice.IsOther ? Tr("기타", "Other") : slice.Label;

    /// The wedge (or ring part) a slice fills.
    private static Geometry Sector(PieChartPlan p, PieSlice s)
    {
        if (s.SweepAngle >= FullTurn - TurnTolerance)
        {
            var disc = new EllipseGeometry(new Point(p.Cx, p.Cy), p.OuterRadius, p.OuterRadius);
            if (p.InnerRadius <= 0) return disc;
            return new CombinedGeometry(GeometryCombineMode.Exclude, disc, new EllipseGeometry(new Point(p.Cx, p.Cy), p.InnerRadius, p.InnerRadius));
        }
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(s.StartX, s.StartY), true, true);
            ctx.ArcTo(new Point(s.EndX, s.EndY), new Size(p.OuterRadius, p.OuterRadius), 0, s.LargeArc, SweepDirection.Clockwise, true, false);
            if (p.InnerRadius > 0)
            {
                ctx.LineTo(new Point(s.InnerEndX, s.InnerEndY), true, false);
                ctx.ArcTo(new Point(s.InnerStartX, s.InnerStartY), new Size(p.InnerRadius, p.InnerRadius), 0, s.LargeArc, SweepDirection.Counterclockwise, true, false);
            }
            else
            {
                ctx.LineTo(new Point(p.Cx, p.Cy), true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private void DrawSingleStackedBar(DrawingContext dc, SingleStackedBarPlan p, LiveCardChartInk ink)
    {
        foreach (var slice in p.Slices)
        {
            if (slice.Width <= 0) continue;
            var shape = Rounded(slice.X, slice.Y, slice.Width, slice.Height, slice.Radii);
            dc.DrawGeometry(ink.Of(slice.ColorIndex), null, shape);
            Tip(new RectangleGeometry(new Rect(slice.X, slice.Y - HitReach, slice.Width, slice.Height + (2 * HitReach))), slice.Label, slice.ValueText + "  " + slice.PercentText);
        }
        foreach (var row in p.Rows) DrawRow(dc, row.X, row.Y, row.Width, row.Height, row.ColorIndex, row.Label, row.ValueText, row.PercentText, ink);
    }

    private void DrawRadial(DrawingContext dc, RadialChartPlan p, LiveCardChartInk ink)
    {
        foreach (var ring in p.Rings)
        {
            var track = Arc(ring.Radius, ring.StartX, ring.StartY, ring.TrackEndX, ring.TrackEndY, ring.TrackSweepAngle > 180);
            var band = new Pen(ink.Grid.Brush, ring.Thickness);
            dc.DrawGeometry(null, band, track);
            if (ring.HasArc)
            {
                var arc = Arc(ring.Radius, ring.StartX, ring.StartY, ring.EndX, ring.EndY, ring.LargeArc);
                dc.DrawGeometry(null, new Pen(ink.Of(ring.ColorIndex), ring.Thickness), arc);
            }
            Tip(track.GetWidenedPathGeometry(band), ring.Label, ring.ValueText);
        }
        foreach (var row in p.Rows) DrawRow(dc, row.X, row.Y, row.Width, row.Height, row.ColorIndex, row.Label, row.ValueText, "", ink);
    }

    /// A clockwise arc of radius `radius` from one point to another (a stroke along a ring's centre).
    private static Geometry Arc(double radius, double fromX, double fromY, double toX, double toY, bool large)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(fromX, fromY), false, false);
            ctx.ArcTo(new Point(toX, toY), new Size(radius, radius), 0, large, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }
}
