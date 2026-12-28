using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A share along a line in the shape picked for every gauge (GaugeShapes). Its height is that of a ruler; the thin line lies
/// in the middle of it, so what stands round it is the same for both.
internal sealed class GaugeBar : Gauge
{
    /// How high it is where nobody says otherwise, and how much lower the strokes between the taller ones are.
    private const double High = 14, Low = 10 / High;

    /// How wide a stroke is, and about how much of the width there is one more in each quarter for.
    private const double Stroke = 2, Step = 24;

    /// How thick the line is.
    private const double Thick = 4;

    public GaugeBar(double height = High) => Height = height;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (GaugeShapes.Now == GaugeShape.Ruler) Ruler(drawingContext);
        else Line(drawingContext);
    }

    private void Line(DrawingContext drawingContext)
    {
        double w = ActualWidth, thick = Math.Min(Thick, ActualHeight), round = thick / 2, y = (ActualHeight - thick) / 2;
        drawingContext.DrawRoundedRectangle(Rest, null, new Rect(0, y, w, thick), round, round);
        if (Share <= 0) return;
        // the least a share above nothing fills: a dot as round as the line is thick
        double filled = Math.Min(w, Math.Max(thick, Share * w));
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
        int quarter = Math.Max(1, (int)Math.Round(ActualWidth / Step)), last = 4 * quarter;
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
        _ => Math.Min((int)Math.Round(share * last), last - 1),
    };
}
