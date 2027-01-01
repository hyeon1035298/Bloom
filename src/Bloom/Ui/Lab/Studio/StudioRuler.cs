using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A ruler along the canvas's top or left edge: it counts from the chosen artboard's corner, in its pixels or in
/// percent of its side, and the span of what is chosen is tinted. Drawn again only when the canvas says it moved.
internal sealed class StudioRuler : FrameworkElement
{
    /// How thick a ruler is.
    public const double Thick = 24;

    /// Least room between two numbers, on the screen; a percent ruler stands closer.
    private const double LeastPixels = 56, LeastPercent = 30;

    private const double LabelSize = 12, Major = 6, Minor = 3.5, LabelGap = 3;

    private readonly StudioCanvas canvas;
    private readonly bool down;

    /// `down`: the ruler at the left edge.
    public StudioRuler(StudioCanvas canvas, bool down)
    {
        this.canvas = canvas;
        this.down = down;
        if (down) Width = Thick;
        else Height = Thick;
        ClipToBounds = true;
        IsHitTestVisible = false;
        canvas.ViewChanged += InvalidateVisual;
    }

    /// Counts in percent of the artboard's side rather than its pixels.
    public bool Percent { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        double length = down ? ActualHeight : ActualWidth, dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(StudioInk.Still(StudioStage.RulerGround), null, new Rect(RenderSize));
        if (canvas.Chosen is { } board)
        {
            if (canvas.Selection is { } s) Span(dc, canvas.OnScreen(s.Board, s.Area));
            var place = canvas.OnScreen(board, new Rect(0, 0, board.Width, board.Height));
            double zero = down ? place.Y : place.X, side = down ? board.Height : board.Width;
            double unit = canvas.Zoom * (Percent ? side / 100 : 1); // one number's worth on the screen
            Ticks(dc, length, zero, unit, Percent ? LeastPercent : LeastPixels, dpi);
        }
        if (!StyleForm.Now.Bands.Lines) return;
        var edge = StudioPen.Line(StudioRule.Ink, 1, false);
        if (down) dc.DrawLine(edge, new Point(Thick - 0.5, 0), new Point(Thick - 0.5, length));
        else dc.DrawLine(edge, new Point(0, Thick - 0.5), new Point(length, Thick - 0.5));
    }

    private void Span(DrawingContext dc, Rect r)
    {
        var span = down ? new Rect(0, r.Y, Thick, r.Height) : new Rect(r.X, 0, r.Width, Thick);
        dc.DrawRectangle(StudioInk.Span, null, span);
    }

    private void Ticks(DrawingContext dc, double length, double zero, double unit, double least, double dpi)
    {
        if (unit <= 0) return;
        FormattedText Words(string text) => StudioPen.Words(text, LabelSize, Theme.P.TextFaint, FontWeights.Normal, dpi);
        // a very small picture counts to thousands of percent: the numbers at the two ends are the widest
        double widest = Math.Max(Words(Number(-zero / unit)).Width, Words(Number((length - zero) / unit)).Width);
        double step = Step(Math.Max(least, widest + LabelGap * 2) / unit);
        List<Rect> ticks = [];
        for (double n = Math.Floor(-zero / unit / step) * step; ; n += step)
        {
            double at = Math.Round(zero + n * unit) + 0.5, half = Math.Round(zero + (n + step / 2) * unit) + 0.5;
            if (at > length) break;
            ticks.Add(Tick(at, Major));
            ticks.Add(Tick(half, Minor));
            var words = Words(Percent && Math.Abs(n) < step / 2 ? "0%" : Number(n));
            if (at + LabelGap + words.Width > length) break; // no number cut in two at the end
            if (down)
            {
                dc.PushTransform(new RotateTransform(-90, 0, at));
                dc.DrawText(words, new Point(-words.Width - LabelGap, at + 1));
                dc.Pop();
            }
            else dc.DrawText(words, new Point(at + LabelGap, 1));
        }
        var ink = Theme.P.TextFaint.CloneCurrentValue();
        ink.Opacity = 0.5;
        ink.Freeze();
        StrokeRow.Draw(dc, ink, ticks, 0);
    }

    private static string Number(double n) => Math.Round(n).ToString(CultureInfo.InvariantCulture);

    private Rect Tick(double at, double size) => down
        ? new Rect(Thick - size, at - 0.5, size, 1)
        : new Rect(at - 0.5, Thick - size, 1, size);

    /// The round number (1, 2 or 5 and noughts, at least 1) from `least` up.
    internal static double Step(double least)
    {
        if (least <= 1) return 1;
        double ten = Math.Pow(10, Math.Floor(Math.Log10(least)));
        foreach (double k in new[] { 1.0, 2, 5 })
            if (k * ten >= least) return k * ten;
        return 10 * ten;
    }
}
