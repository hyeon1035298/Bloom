using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.Charts;

namespace Bloom.Ui.Board;

/// What every chart draws the same way: the legend, the axis names, the swatches, the rounded bars, the tooltips.
internal sealed partial class LiveCardChart
{
    /// The legend's swatch: 8 across with a corner of 2.
    private const double Swatch = 8, SwatchRadius = 2;

    /// The room a mark's tooltip area reaches past the mark, so a thin bar or a dot is easy to hit.
    private const double HitReach = 3;

    private void DrawLegend(DrawingContext dc, ChartLegend legend, LiveCardChartInk ink)
    {
        if (!legend.Show) return;
        foreach (var item in legend.Items)
        {
            dc.DrawRoundedRectangle(ink.Of(item.ColorIndex), null, new Rect(item.SwatchX, item.SwatchY, Swatch, Swatch), SwatchRadius, SwatchRadius);
            LiveCardChartText.Draw(dc, item.Label, LiveCardChartText.Small, ink.Dim, item.TextX, item.TextY, "start", ink.PixelsPerDip);
        }
    }

    private static void DrawAxisLabels(DrawingContext dc, IReadOnlyList<ChartAxisLabel> labels, LiveCardChartInk ink)
    {
        foreach (var label in labels) LiveCardChartText.Draw(dc, label.Text, LiveCardChartText.Small, ink.Dim, label.X, label.Y, label.Anchor, ink.PixelsPerDip);
    }

    /// The horizontal gridlines at the y ticks (the zero line stronger) and their numbers at the left.
    private static void DrawYTicks(DrawingContext dc, ChartPlot plot, IReadOnlyList<ChartYTick> ticks, LiveCardChartInk ink)
    {
        foreach (var tick in ticks)
        {
            dc.DrawLine(tick.IsZero ? ink.Axis : ink.Grid, new Point(plot.X, tick.Y), new Point(plot.X + plot.Width, tick.Y));
            LiveCardChartText.Draw(dc, tick.Text, LiveCardChartText.Small, ink.Dim, tick.TextX, tick.TextY, "end", ink.PixelsPerDip);
        }
    }

    /// The vertical gridlines at the x ticks (the zero line stronger) and their numbers below.
    private static void DrawXTicks(DrawingContext dc, ChartPlot plot, IReadOnlyList<ChartXTick> ticks, LiveCardChartInk ink)
    {
        foreach (var tick in ticks)
        {
            dc.DrawLine(tick.IsZero ? ink.Axis : ink.Grid, new Point(tick.X, plot.Y), new Point(tick.X, plot.Y + plot.Height));
            LiveCardChartText.Draw(dc, tick.Text, LiveCardChartText.Small, ink.Dim, tick.TextX, tick.TextY, "middle", ink.PixelsPerDip);
        }
    }

    private static void DrawCategoryLabels(DrawingContext dc, IReadOnlyList<ChartCategoryLabel> labels, LiveCardChartInk ink)
    {
        foreach (var label in labels) LiveCardChartText.Draw(dc, label.Text, LiveCardChartText.Small, ink.Dim, label.X, label.Y, label.Anchor, ink.PixelsPerDip);
    }

    /// A tooltip area for the mark `area`: the lines of `lines` one under the other (empty ones left out).
    private void Tip(Geometry area, params string[] lines)
    {
        if (area.CanFreeze) area.Freeze();
        hits.Add(new LiveCardChartHit(area, string.Join("\n", Array.FindAll(lines, l => l.Length > 0))));
    }

    /// A tooltip area of a round mark centred on `centre`.
    private void TipDot(Point centre, double radius, params string[] lines) => Tip(new EllipseGeometry(centre, radius + HitReach, radius + HitReach), lines);

    /// The rectangle with the corner radii of `radii`.
    private static Geometry Rounded(double x, double y, double width, double height, ChartRadii radii)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x + radii.TopLeft, y), true, true);
            ctx.LineTo(new Point(x + width - radii.TopRight, y), true, false);
            if (radii.TopRight > 0) ctx.ArcTo(new Point(x + width, y + radii.TopRight), new Size(radii.TopRight, radii.TopRight), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(x + width, y + height - radii.BottomRight), true, false);
            if (radii.BottomRight > 0) ctx.ArcTo(new Point(x + width - radii.BottomRight, y + height), new Size(radii.BottomRight, radii.BottomRight), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(x + radii.BottomLeft, y + height), true, false);
            if (radii.BottomLeft > 0) ctx.ArcTo(new Point(x, y + height - radii.BottomLeft), new Size(radii.BottomLeft, radii.BottomLeft), 0, false, SweepDirection.Clockwise, true, false);
            ctx.LineTo(new Point(x, y + radii.TopLeft), true, false);
            if (radii.TopLeft > 0) ctx.ArcTo(new Point(x + radii.TopLeft, y), new Size(radii.TopLeft, radii.TopLeft), 0, false, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    /// The line through `points` (an open figure), or an empty geometry for none.
    private static Geometry Polyline(IReadOnlyList<ChartPoint> points, bool closed = false)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            if (points.Count > 0)
            {
                ctx.BeginFigure(new Point(points[0].X, points[0].Y), closed, closed);
                for (int i = 1; i < points.Count; i++) ctx.LineTo(new Point(points[i].X, points[i].Y), true, true);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    /// The pen of a series' line: 2 across, joined round.
    private static Pen LinePen(Brush brush, double width) => new(brush, width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    /// A swatch and a row's words: the name at the left (cut when it does not fit), the value and the share at the right.
    private void DrawRow(DrawingContext dc, double x, double y, double width, double height, int colorIndex, string label, string value, string share, LiveCardChartInk ink)
    {
        const double LabelGap = 13, ShareWidth = 30, ValueGap = 10;
        double mid = y + (height / 2);
        dc.DrawRoundedRectangle(ink.Of(colorIndex), null, new Rect(x, mid - (Swatch / 2), Swatch, Swatch), SwatchRadius, SwatchRadius);
        double right = x + width;
        if (share.Length > 0)
        {
            var percent = LiveCardChartText.Make(share, LiveCardChartText.Body, ink.Faint, ink.PixelsPerDip);
            dc.DrawText(percent, new Point(right - percent.Width, mid - (percent.Height / 2)));
            right -= ShareWidth + ValueGap;
        }
        var amount = LiveCardChartText.Make(value, LiveCardChartText.Body, ink.Text, ink.PixelsPerDip);
        dc.DrawText(amount, new Point(right - amount.Width, mid - (amount.Height / 2)));
        double room = Math.Max(1, right - amount.Width - ValueGap - (x + LabelGap));
        var name = LiveCardChartText.Make(label, LiveCardChartText.Body, ink.Dim, ink.PixelsPerDip, room, oneLine: true);
        dc.DrawText(name, new Point(x + LabelGap, mid - (name.Height / 2)));
    }
}
