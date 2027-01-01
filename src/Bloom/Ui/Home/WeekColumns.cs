using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 이번 주 across a wide plate: a column for each day, today's twice as wide, with that day's reminders as rows under its
/// name. A press on the rest of a column adds a reminder to that day.
internal static class WeekColumns
{
    /// Between two columns, with the line in the middle of it, and how much less than them that is high at each end.
    private const double Apart = 13, LineShort = 8;

    /// Today's date, and the room it has before the name of the day.
    private const double Date = 28, DateWide = 42;

    public static HomeBody Lay(Section s, HomeSpot at, DateTime today, List<TimerEntry> events, Action<DateTime> open, int lines)
    {
        double one = (at.Inner + 2 * DayRows.Out - (WeekStrip.Days - 1) * Apart) / (WeekStrip.Days + 1);
        double From(int day) => day == 0 ? 0 : one + day * (one + Apart);
        double Wide(int day) => day == 0 ? 2 * one : one;

        var strip = new Placed(at.Inner + 2 * DayRows.Out, at.Body);
        List<Rect> places = [DayRows.Line(0, 0, at.Inner, at.Body)];
        for (int day = 0, i = 0; day < WeekStrip.Days; day++)
        {
            var date = today.AddDays(day);
            var on = events.FindAll(e => e.DueAt.Date == date);
            int first = i, rows = Math.Min(on.Count, lines);
            for (; i < first + rows; i++) places.Add(new Rect(From(day) - DayRows.Out, (i - first + 1) * HomeGrid.Module, Wide(day), HomeGrid.Module));
            TimerCard.Reminders(s, first, rows, Wide(day) - 2 * DayRows.Out, double.PositiveInfinity);
            strip.Put(WeekStrip.Button(date, on, Head(date, day == 0, on.Count - rows), open), From(day), 0, Wide(day), at.Body);
            if (day > 0) strip.Put(new Border { Background = Theme.P.Rule, SnapsToDevicePixels = true }, From(day) - (Apart + 1) / 2, LineShort, 1, at.Body - 2 * LineShort);
        }
        var body = new DayRows(at, i => places[i]);
        body.Children.Add(strip);
        return HomeBody.Of(s.Items.Count, body);
    }

    /// `more`: how many reminders of the day have no row under it.
    private static DockPanel Head(DateTime date, bool today, int more)
    {
        var head = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Height = HomeGrid.Module, Margin = new Thickness(DayRows.Out, 0, DayRows.Out, 0) };
        if (more > 0)
        {
            var rest = Theme.T($"+{more}", Row.HomeRest, Theme.P.TextFaint);
            DockPanel.SetDock(rest, Dock.Right);
            head.Children.Add(rest);
        }
        if (today)
        {
            var day = Figure.Of(date.Day.ToString(CultureInfo.InvariantCulture), Date, Theme.P.Text);
            day.Width = DateWide;
            day.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(day);
        }
        head.Children.Add(Theme.T(date.ToString(today ? "dddd" : "ddd d", Lang.Culture), DayList.Name, today ? Theme.P.Text : Theme.P.TextDim));
        return head;
    }
}
