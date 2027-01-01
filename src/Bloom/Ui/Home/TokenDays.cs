using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;

namespace Bloom.Ui;

/// The days of the token blocks, or the hours, weeks or months of their period: a bar for each, as tall as its part of the
/// highest one's, the last (now) in the accent and days off fainter than working days. Under them each has its number, or
/// where they stand too close the first has its day and the last its own with its tokens; over them, in a high place, the
/// highest one says when it was. `quiet` (TokenSheet), the words stand elsewhere: the bars fill the place in one tone, and only
/// the one under the pointer is in the accent. All of it is one element that draws itself, and the pointer's place tells one's
/// numbers.
internal sealed class TokenDays : FrameworkElement
{
    /// What the words under the bars take with the room over them, and the middle of their line from the foot.
    private const double Foot = 24, FootMiddle = 9;

    /// From how high on the highest bar's words stand over the bars, the room for them, the middle of their line, and the
    /// least width for them.
    private const double PeakFrom = 108, PeakHigh = 21, PeakMiddle = 8, PeakLeast = 240;

    /// From how far apart on each bar has its number.
    private const double NumbersFrom = 20;

    /// A bar's corners, the least a bar above nothing rises, and between two words of a line.
    private const double Corner = 2, Least = 2, Between = 12;

    /// The same where they are quiet: they lie close, as wide as the place makes them, and one of nothing still shows its place.
    private const double QuietGap = 2, QuietPart = 0.3, QuietLeast = 1.5;

    private readonly TokenView view;
    private readonly bool quiet;
    private readonly int peak;
    private int told = -1;
    private double[] heights = [];

    public TokenDays(TokenView view, bool quiet = false)
    {
        (this.view, this.quiet) = (view, quiet);
        for (int i = 1; i < view.Bars.Count; i++)
            if (view.Bars[i].Counts.Total > view.Bars[peak].Counts.Total) peak = i;
        if (view.Bars.Count > 0) ToolTip = new ToolTip { Placement = PlacementMode.Top };
    }

    private BarPlaces Places => quiet ? Close(ActualWidth, view.Bars.Count) : BarPlaces.Of(ActualWidth, view.Bars.Count);

    /// How high each quiet bar is, as a part of the place.
    public double[] Heights
    {
        get => heights;
        set
        {
            heights = value;
            InvalidateVisual();
        }
    }

    /// Bars from end to end with the least room between them.
    internal static BarPlaces Close(double width, int count)
    {
        if (count <= 0 || width <= 0) return default;
        double gap = count == 1 ? 0 : Math.Min(QuietGap, QuietPart * width / count);
        return new BarPlaces((width - (count - 1) * gap) / count, gap);
    }

    /// Days that are none of the week's working days; hours, weeks and months have none.
    private bool Off(DateTime day) => view.Unit == TokenUnit.Day && day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var places = Places;
        if (ToolTip is not ToolTip tip || places.Step <= 0) return;
        // half the gap at each side is the bar's too, so the pointer is always over one
        int at = Math.Clamp((int)((e.GetPosition(this).X + places.Gap / 2) / places.Step), 0, view.Bars.Count - 1);
        if (at == told) return;
        told = at;
        if (quiet) InvalidateVisual();
        tip.Content = TokenViews.BarTip(view.Bars[at], view.Unit);
        tip.PlacementRectangle = new Rect(at * places.Step, 0, places.Wide, ActualHeight);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        told = -1;
        if (quiet) InvalidateVisual();
    }

    private void Quiet(DrawingContext drawingContext)
    {
        var places = Places;
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale * Shots.Scale;
        double On(double at) => Math.Round(at * pixels) / pixels;
        List<Rect> rest = [], lit = [];
        for (int i = 0; i < Math.Min(heights.Length, view.Bars.Count); i++)
        {
            double left = On(i * places.Step), right = On(i * places.Step + places.Wide), tall = On(Math.Clamp(heights[i] * ActualHeight, QuietLeast, ActualHeight));
            (i == told ? lit : rest).Add(new Rect(left, ActualHeight - tall, Math.Max(1 / pixels, right - left), tall));
        }
        StrokeRow.Draw(drawingContext, UiStyle.Lit ? Theme.P.Text : Theme.P.Bar, rest, Corner);
        StrokeRow.Draw(drawingContext, UiStyle.Lit ? Theme.P.TextDim : Theme.P.Accent, lit, Corner);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // under the pointer everywhere
        if (quiet)
        {
            if (ActualWidth > 0 && ActualHeight > QuietLeast) Quiet(drawingContext);
            return;
        }
        var bars = view.Bars;
        int last = bars.Count - 1;
        if (last < 0 || ActualHeight <= Foot) return;
        var places = Places;
        // on whole pixels of the screen, where every bar is as sharp and as wide as the next
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale * Shots.Scale, wide = Math.Max(1, Math.Round(places.Wide * pixels)) / pixels;
        double Left(int bar) => Math.Round(bar * places.Step * pixels) / pixels;
        double foot = ActualHeight - Foot, top = ActualHeight >= PeakFrom ? PeakHigh : 0, high = Math.Max(0, foot - top), most = Math.Max(1, bars[peak].Counts.Total);
        List<Rect> latest = [], off = [], days = [];
        for (int i = 0; i <= last; i++)
        {
            if (bars[i].Counts.Total <= 0) continue;
            double tall = Math.Min(high, Math.Max(Least, Math.Round(high * bars[i].Counts.Total / most)));
            (i == last ? latest : Off(bars[i].Start) ? off : days).Add(new Rect(Left(i), foot - tall, wide, tall));
        }
        StrokeRow.Draw(drawingContext, Theme.P.Accent, latest, Corner);
        StrokeRow.Draw(drawingContext, UiStyle.Lit ? Theme.P.TextFaint : Theme.P.Bar, off, Corner);
        StrokeRow.Draw(drawingContext, UiStyle.Lit ? Theme.P.Text : Theme.P.BarDay, days, Corner);
        void Say(FormattedText words, double x, double middle) => drawingContext.DrawText(words, new Point(x, middle - words.Height / 2));
        if (places.Step >= NumbersFrom && view.Unit is TokenUnit.Day or TokenUnit.Hour)
        {
            for (int i = 0; i <= last; i++) Say(Words((view.Unit == TokenUnit.Day ? bars[i].Start.Day : bars[i].Start.Hour).ToString(CultureInfo.InvariantCulture), null, i == last), Left(i), ActualHeight - FootMiddle);
        }
        else
        {
            var now = Words(TokenViews.LastBar(view), TokenViews.Count(bars[last].Counts.Total));
            Say(now, last == 0 ? 0 : ActualWidth - now.Width, ActualHeight - FootMiddle);
            var first = Words(TokenViews.When(bars[0].Start, view.Unit));
            if (last > 0 && first.Width + Between + now.Width <= ActualWidth) Say(first, 0, ActualHeight - FootMiddle);
        }
        if (top <= 0 || ActualWidth < PeakLeast || bars[peak].Counts.Total <= 0) return;
        // its end over that of its bar, or its start over the bar's where it would leave the block
        var highest = Words(TokenViews.When(bars[peak].Start, view.Unit), TokenViews.Count(bars[peak].Counts.Total));
        double end = Left(peak) + wide;
        Say(highest, end >= highest.Width ? end - highest.Width : Math.Min(Left(peak), ActualWidth - highest.Width), PeakMiddle);
    }

    /// `when`, faint or (`ink`) in the ink, with a number in the ink after it.
    private FormattedText Words(string when, string? count = null, bool ink = false)
    {
        var words = new FormattedText(count is null ? when : $"{when} {count}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, Theme.Regular, FontStretches.Normal), Row.HomeRest,
            ink ? Theme.P.Text : Theme.P.TextFaint, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (count is not null) words.SetForegroundBrush(Theme.P.Text, when.Length + 1, count.Length);
        return words;
    }
}
