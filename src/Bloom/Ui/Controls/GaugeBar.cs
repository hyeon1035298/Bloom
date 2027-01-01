using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// A share along a line in the shape picked for every gauge (GaugeShapes). Its height is that of a ruler; the thin line lies
/// in the middle of it, so what stands round it is the same for both.
internal sealed class GaugeBar : Gauge
{
    /// How high it is where nobody says otherwise, and how much lower the strokes between the taller ones are.
    private const double High = 14, Low = 10 / High;

    /// How wide a stroke is, and about how much of the width there is one more in each quarter for.
    private const double Stroke = 2, Step = 24;

    /// How thick the line is where nobody says otherwise.
    private const double Thick = 4;

    private readonly double thick;

    /// `thick`: the line's own thickness, for one that is a card's main reading (5) or stands by itself (8). A ruler goes by
    /// the height alone.
    public GaugeBar(double height = High, double thick = Thick) => (Height, this.thick) = (height, thick);

    /// The shared low-profile reading under an account or countdown, including in a narrow column.
    internal static GaugeBar Compact(double share = 0, Fullness level = Fullness.Fine) =>
        new(GaugeShapes.Now == GaugeShape.Ruler ? 8 : Thick)
        {
            Share = share,
            Fill = level.Ink() ?? Theme.P.Accent,
        };

    /// A preview of a particular shape, even while another one is selected.
    public GaugeShape? Preview { get; init; }

    private bool IsRuler => (Preview ?? GaugeShapes.Now) == GaugeShape.Ruler;

    // A single step may change even for less than half a pixel on a compact gauge.
    protected override bool SameInk(double from, double to) => !IsRuler && base.SameInk(from, to);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (IsRuler) Ruler(drawingContext);
        else Line(drawingContext);
    }

    private void Line(DrawingContext drawingContext)
    {
        double w = ActualWidth, thick = Math.Min(this.thick, ActualHeight), round = thick / 2, y = (ActualHeight - thick) / 2;
        drawingContext.DrawRoundedRectangle(Rest, null, new Rect(0, y, w, thick), round, round);
        if (Share <= 0) return;
        // A short rail should not turn a one-percent balance into a four-pixel dot.
        double filled = Share * w;
        round = Math.Min(round, filled / 2);
        drawingContext.DrawRoundedRectangle(Ink, null, new Rect(0, y, filled, thick), round, round);
    }

    /// Thin strokes, lit from the left for a share of them. Those at the ends, the half and the quarters are taller, so that
    /// how much there is can be read off them.
    private void Ruler(DrawingContext drawingContext)
    {
        // on whole pixels of the screen, where every stroke is as sharp and as wide as the next; what the step leaves over
        // makes single gaps a pixel wider, so that the last stroke ends where the bar does
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale * Shots.Scale;
        double stroke = Math.Max(1, Math.Round(Stroke * pixels)), room = Math.Round(ActualWidth * pixels) - stroke;
        int quarter = Math.Max(ActualWidth >= 26 ? 2 : 1, (int)Math.Round(ActualWidth / Step, MidpointRounding.AwayFromZero));
        if (quarter == 2 && room < 8 * (stroke + 1)) quarter = 1;
        int last = 4 * quarter;
        if (room < last * (stroke + 1)) return;
        double wide = stroke / pixels, low = Math.Round(ActualHeight * Low * pixels) / pixels;
        List<Rect> lit = [], rest = [];
        for (int i = 0; i <= last; i++)
        {
            double high = i % quarter == 0 ? ActualHeight : low;
            (i <= Lit(last) ? lit : rest).Add(new Rect(Math.Round(i * room / last) / pixels, (ActualHeight - high) / 2, wide, high));
        }
        StrokeRow.Draw(drawingContext, Ink, lit, wide / 2);
        StrokeRow.Draw(drawingContext, Rest, rest, wide / 2);
    }

    /// The last stroke that is lit, of the one at the start and `last` after it.
    private int Lit(int last) => Reached(Share, last);

    /// None for nothing, and that at the end for a whole one only.
    internal static int Reached(double share, int last) => share switch
    {
        <= 0 => -1,
        >= 1 => last,
        _ => Math.Min((int)Math.Round(share * last, MidpointRounding.AwayFromZero), last - 1),
    };
}
