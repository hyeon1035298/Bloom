using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The next seven days in a strip over the reminders, or beside them on a wide plate. On one wider still each day has its
/// own reminders under it instead (WeekColumns).
internal static class WeekStrip
{
    public const int Days = 7;
    // Eight shares (today takes two) of at least 90 DIPs including the row shoulders.
    private const double Across = 784, Strip = 72, WithDay = 260, Cell = 44, TodayHeight = 58, Dot = 4;
    private const double Least = Days * 24 + 2 * (HomeSpot.Side - DayRows.Out);
    private const double DaySize = 16, Name = 18, Small = TextSize.Aside, Gap = 10;

    internal static (bool Across, bool Beside, int Lines) Shape(double wide, int rows) =>
        wide >= Across && rows > 2 ? (true, false, rows - 1) :
        wide >= DayRows.Split ? (false, true, rows) : (false, false, Math.Max(0, rows - 2));

    /// The heights it has a design for with `events`. The columns come with room for the fullest day, the list for five rows.
    public static HomeSpec Size(double wide, List<TimerEntry> events)
    {
        const int least = 2, most = 6, narrowMost = 7, usual = 5, columns = 3;
        if (wide < Across) return HomeSpec.Between(least, wide >= DayRows.Split ? most : narrowMost, usual, Least);
        int fullest = events.GroupBy(e => e.DueAt.Date).Select(day => day.Count()).DefaultIfEmpty().Max();
        return HomeSpec.Between(least, most, Math.Clamp(1 + fullest, columns, usual), Least);
    }

    public static HomeBody Lay(Section s, HomeSpot at, DateTime today, List<TimerEntry> events, Action<DateTime> open)
    {
        var (across, beside, lines) = Shape(at.Inner, at.Rows);
        if (across) return WeekColumns.Lay(s, at, today, events, open, lines);
        double wide = beside ? at.Middle - DayRows.HalfGap : at.Inner;
        double high = beside ? at.Body : Strip;
        double x = beside ? at.Middle + DayRows.HalfGap : 0, y = beside ? 0 : Strip;
        int count = Math.Min(s.Items.Count, lines);
        TimerCard.Reminders(s, 0, count, at.Inner - x, WithDay);
        var rows = new DayRows(at, i => i == 0 ? DayRows.Line(0, 0, wide, high)
            : DayRows.Line(x, y + (i - 1) * HomeGrid.Module, at.Inner - x));
        var strip = new Grid { Height = high };
        if (beside && high > Strip) strip.Children.Add(Today(today, high - Strip));
        var days = new Grid { Height = Strip, VerticalAlignment = VerticalAlignment.Bottom };
        for (int i = 0; i < Days; i++)
        {
            var date = today.AddDays(i);
            var on = events.FindAll(e => e.DueAt.Date == date);
            days.ColumnDefinitions.Add(new ColumnDefinition());
            var hit = Button(date, on, Day(date, i == 0, on.Count > 0, (wide + 2 * DayRows.Out) / Days), open);
            Grid.SetColumn(hit, i);
            days.Children.Add(hit);
        }
        strip.Children.Add(days);
        rows.Children.Add(strip);
        return HomeBody.Of(count, rows);
    }

    /// What is pressed for a day, with `on`, its reminders, in its tip.
    public static InvokeBorder Button(DateTime date, List<TimerEntry> on, FrameworkElement content, Action<DateTime> open)
    {
        var hit = new InvokeBorder(() => open(date))
        {
            Child = content,
            CornerRadius = Radii.Row,
            ToolTip = string.Join("\n", on.Select(e => $"{TimerWords.Clock(e.DueAt)}  {TimerWords.Marked(e)}").Prepend(date.ToString("D", Lang.Culture))),
        };
        hit.TakePointer(plane: true);
        return hit;
    }

    private static Grid Day(DateTime date, bool today, bool marked, double wide)
    {
        var box = new Grid();
        if (today)
            box.Children.Add(new SmoothBorder { MaxWidth = Cell, Height = TodayHeight, CornerRadius = Radii.Row, Background = Theme.P.Selected });
        var names = Lang.Culture.DateTimeFormat;
        string weekday = wide < 30 ? names.GetShortestDayName(date.DayOfWeek) : names.GetAbbreviatedDayName(date.DayOfWeek);
        var letter = Theme.T(weekday, Small, today ? Theme.P.TextDim : Theme.P.TextFaint);
        var day = Theme.T(date.Day.ToString(CultureInfo.InvariantCulture), DaySize, Theme.P.Text, today ? Theme.Semi : Theme.Regular);
        letter.HorizontalAlignment = day.HorizontalAlignment = HorizontalAlignment.Center;
        letter.Margin = new Thickness(0, 0, 0, 28);
        day.Margin = new Thickness(0, 12, 0, 0);
        box.Children.Add(letter);
        box.Children.Add(day);
        if (marked) box.Children.Add(new Ellipse { Width = Dot, Height = Dot, Fill = Theme.P.TextFaint, Margin = new Thickness(0, 44, 0, 0) });
        return box;
    }

    private static DockPanel Today(DateTime date, double height)
    {
        var line = new DockPanel { Height = height, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(DayRows.Out, 0, DayRows.Out, 0) };
        bool one = height == HomeGrid.Module;
        string month = date.ToString("Y", Lang.Culture);
        var weekday = Theme.T(date.ToString("dddd", Lang.Culture), Name, Theme.P.Text, Theme.Semi);
        if (one)
        {
            var when = Theme.T(month, Small, Theme.P.TextFaint);
            when.Margin = new Thickness(Gap, 0, 0, 0);
            DockPanel.SetDock(when, Dock.Right);
            line.Children.Add(when);
            weekday.Text = date.ToString(Tr("d일 dddd", "dddd d"), Lang.Culture);
            line.Children.Add(weekday);
        }
        else
        {
            double size = Math.Min(88, height - 16);
            var day = Figure.Of(date.Day.ToString(CultureInfo.InvariantCulture), size, Theme.P.Text);
            day.VerticalAlignment = VerticalAlignment.Center;
            day.Margin = new Thickness(-size * 0.05, 0, Gap, 0);
            line.Children.Add(day);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(weekday);
            words.Children.Add(Theme.T(month, Small, Theme.P.TextFaint));
            line.Children.Add(words);
        }
        return line;
    }
}
