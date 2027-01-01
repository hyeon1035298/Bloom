using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// One draw surface instead of a control per day. The last (partial) week and the first
/// line up with the user's calendar, including at a change of month or year.
internal sealed class TokenActivity : FrameworkElement
{
    private const int Rows = 7, Caption = 22;
    private const double RowGap = 2.5;
    private static readonly Typeface Face = new(Theme.Sans, FontStyles.Normal, Theme.Medium, FontStretches.Normal);
    private readonly MotionTrack entrance = new();
    private ActivityPeriod period;
    private IReadOnlyList<TokenDay> days = [];
    private PointValue[] points = [];
    private int cursor = -1;
    private double high;
    private bool Matrix => period == ActivityPeriod.Daily;
    private bool Costs => period == ActivityPeriod.Cost;
    private double Plot => Costs ? ActualHeight : Math.Max(0, ActualHeight - Caption);
    private double Slot => points.Length == 0 ? 0 : ActualWidth / (points[^1].Column + 1);

    internal readonly record struct PointValue(int Start, int End, int Column, int Row, long Tokens);

    public TokenActivity(ActivityPeriod initial)
    {
        period = initial;
        if (!Costs) MinHeight = 128;
        ClipToBounds = true;
        ToolTipService.SetInitialShowDelay(this, 180);
        ToolTipService.SetBetweenShowDelay(this, 150);
        ToolTipService.SetShowDuration(this, 30000);
    }

    public void SetDays(IReadOnlyList<TokenDay> series)
    {
        days = series;
        Prepare();
    }

    public void Change(ActivityPeriod next)
    {
        if (period == next) return;
        period = next;
        Prepare();
        entrance.Play(this, 240, t => Opacity = .4 + .6 * Motion.Out(t), fade: true);
    }

    internal static bool HasPrice(TokenDay day) => TokenEstimate.Of(day).Usd is not null;

    // An idle day has a known zero cost but cannot supply a price for the days with activity.
    internal static bool HasEstimate(IReadOnlyList<TokenDay> series) => TokenEstimate.Of(series).Usd is not null;

    private static int Offset(TokenDay day, DayOfWeek first) => ((int)day.Date.DayOfWeek + Rows - (int)first) % Rows;
    private static double Spacing(double slot) => Math.Min(3, .24 * slot);

    // Keep the same room for all three periods, including when cumulative points use one column per day.
    internal double DailyHeight(double width)
    {
        if (days.Count == 0) return MinHeight;
        int offset = Offset(days[0], Lang.Culture.DateTimeFormat.FirstDayOfWeek);
        int weeks = (offset + days.Count + Rows - 1) / Rows;
        double slot = width / weeks;
        double plot = Rows * (slot - Spacing(slot) + RowGap);
        return Math.Max(MinHeight, Math.Ceiling(Caption + Math.Min(plot, TokenSheet.PlotLimit(width))));
    }

    internal static PointValue[] ArrangeDays(IReadOnlyList<TokenDay> series, ActivityPeriod scale, DayOfWeek first)
    {
        if (series.Count == 0) return [];
        var values = new List<PointValue>(series.Count);
        int offset = Offset(series[0], first);
        int start = 0;
        long running = 0;
        for (int i = 0; i < series.Count; i++)
        {
            int column = (offset + i) / Rows, row = (offset + i) % Rows;
            long tokens = series[i].Tokens;
            running += tokens;
            if (scale == ActivityPeriod.Weekly)
            {
                if (row < Rows - 1 && i + 1 < series.Count) continue;
                values.Add(new(start, i, column, 0, running));
                start = i + 1;
                running = 0;
            }
            else if (scale == ActivityPeriod.Cumulative) values.Add(new(0, i, i, 0, running));
            else if (scale == ActivityPeriod.Cost) values.Add(new(i, i, i, 0, tokens));
            else values.Add(new(i, i, column, row, tokens));
        }
        return [.. values];
    }

    private void Prepare()
    {
        points = ArrangeDays(days, period, Lang.Culture.DateTimeFormat.FirstDayOfWeek);
        high = points.Length == 0 ? 0 : Costs ? days.Max(d => d.Cost) : points.Max(v => v.Tokens);
        string title = period switch
        {
            ActivityPeriod.Cost => Tr("환산액", "Estimated cost"),
            ActivityPeriod.Weekly => Tr("주간", "Weekly"),
            ActivityPeriod.Cumulative => Tr("누적", "Cumulative"),
            _ => Tr("일간", "Daily"),
        };
        AutomationProperties.SetName(this, Costs ? title : Tr("토큰 활동", "Token activity") + " " + title);
        SelectPoint(-1);
        InvalidateVisual();
    }

    private void SelectPoint(int index)
    {
        if (cursor == index) return;
        cursor = index;
        if (cursor < 0) ToolTip = null;
        else
        {
            var value = points[cursor];
            var day = days[value.End];
            string stamp = TokenViews.When(day.Date, TokenUnit.Day);
            if (value.Start != value.End) stamp = TokenViews.When(days[value.Start].Date, TokenUnit.Day) + " – " + stamp;
            string amount = TokenViews.Whole(value.Tokens);
            if (Costs)
            {
                amount = TokenEstimate.Of(day).Tip();
                amount += "\n" + Tr("실제 청구가 아닌 참고용 환산액", "Estimate only, not a bill");
            }
            ToolTip = stamp + "\n" + amount;
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point at = e.GetPosition(this);
        int column = Slot > 0 ? (int)(at.X / Slot) : -1;
        int row = Matrix && Plot > 0 ? (int)(Rows * at.Y / Plot) : 0;
        SelectPoint(at.Y >= Plot ? -1 : Array.FindIndex(points, v => v.Column == column && v.Row == row));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SelectPoint(-1);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Slot <= 0 || Plot <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var p = Theme.P;
        // The page is rebuilt on theme changes. A mutable palette brush would register a
        // change listener for every day, including those of the previous account until GC.
        var ink = p.Dark || p.ContrastTheme ? p.TextStill : (SolidColorBrush)p.Accent.GetCurrentValueAsFrozen();
        double spacing = period == ActivityPeriod.Cumulative ? 0 : Spacing(Slot);
        double span = Math.Max(0, Slot - spacing);
        double row = Plot / Rows;
        double cell = Math.Min(span, Math.Max(0, row - RowGap));
        double start = (Plot - cell * Rows - RowGap * (Rows - 1)) / 2;
        int lastMonth = 0;
        double next = 0;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (int i = 0; i < points.Length; i++)
        {
            var v = points[i];
            var day = days[v.End];
            // A gap still receives pointer events, but doesn't draw an unknown amount as zero.
            if (Costs && !HasPrice(day)) continue;
            double x = v.Column * Slot;
            double fraction = high > 0 ? Math.Clamp((Costs ? day.Cost : v.Tokens) / high, 0, 1) : 0;
            bool on = cursor == i;
            double alpha = on ? 1 : Matrix ? (v.Tokens > 0 ? .15 + .83 * fraction : .09)
                : fraction > 0 ? (Costs ? .89 : .8) : .13;
            if (p.ContrastTheme) alpha = v.Tokens == 0 ? .15 : Math.Max(.32, alpha);
            var tone = ink;
            Rect box;
            double radius;
            if (Matrix)
            {
                if (on) tone = p.Accent;
                box = new Rect(x + (Slot - cell) / 2, start + v.Row * (cell + RowGap), cell, cell);
                radius = Math.Min(2.3, cell / 5);
            }
            else
            {
                double h = Math.Max(fraction > 0 ? 3 : 2, Plot * fraction);
                box = new Rect(x + spacing / 2, Plot - h, span, h);
                radius = period == ActivityPeriod.Cumulative ? 0 : Math.Min(2.3, h / 2);
                if (on) tone = p.Accent;
            }
            dc.PushOpacity(alpha);
            dc.DrawRoundedRectangle(tone, null, box, radius, radius);
            dc.Pop();
            if (Costs || lastMonth == day.Date.Month) continue;
            lastMonth = day.Date.Month;
            if (x < next) continue;
            string month = Lang.Culture.DateTimeFormat.GetAbbreviatedMonthName(lastMonth);
            var label = new FormattedText(month, Lang.Culture, FlowDirection.LeftToRight, Face, 11.5, p.TextDim, dpi);
            double at = Math.Min(ActualWidth - label.Width, x + 1);
            if (at < next) continue;
            dc.DrawText(label, new Point(at, Plot + 5));
            next = at + label.Width + Gutter;
        }
    }

    private const int Gutter = 18;
}
