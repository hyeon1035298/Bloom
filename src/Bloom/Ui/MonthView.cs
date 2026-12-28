using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// The calendar view's month: its name with ‹ 오늘 ›, the weekdays from the day Windows starts a week with, and a cell
/// per day with its number and what is on it, as many as the cell has room for ("+n" for the rest, a dot for all of it).
/// The chosen day fills its cell; only today's number has a round seat. A click picks a day.
internal sealed partial class MonthView : SmoothBorder
{
    private static readonly string[] Weekdays = { Tr("일", "Sun"), Tr("월", "Mon"), Tr("화", "Tue"), Tr("수", "Wed"), Tr("목", "Thu"), Tr("금", "Fri"), Tr("토", "Sat") };

    public Action<DateTime>? DayClicked;
    public Action<int>? MonthStepped;
    public Action? TodayClicked;

    /// Between two cells.
    private const double Gap = 6;

    /// The mark of a day too small for a chip.
    private const double DotSize = 5;

    /// How much of what a search does not match still shows.
    private const double Missed = 0.35;

    /// The room over and under the weekdays' names, with tall cells under them and with small ones.
    private const double NamesAbove = 16, NamesBelow = 5, SmallNamesAbove = 6, SmallNamesBelow = 2;

    /// What the small cells' heading leaves the days beyond the tall ones'.
    private const double SmallGives = NamesAbove + NamesBelow - SmallNamesAbove - SmallNamesBelow;

    private (DateTime month, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks)? shown;
    private MonthCell size = MonthCell.Tall;
    private readonly Grid days = new();

    public MonthView()
    {
        // the cells' height says how much each can show: known once laid out, and again as the window is resized
        days.SizeChanged += (_, _) =>
        {
            int weeks = days.RowDefinitions.Count;
            if (weeks > 0 && (SizeFor(weeks) != size) && shown is { } s) Show(s.month, s.selected, s.marks);
        };
    }

    /// The measures `weeks` lines have room for as laid out now. Judged by the height they would have under the tall
    /// heading, whichever is drawn: the room the small one gives would bring the tall one back, and that the small one again.
    private MonthCell SizeFor(int weeks)
    {
        var (gives, gap) = (SmallGives, Gap);
        return MonthCell.For((days.ActualHeight - (size.Small ? gives : 0)) / weeks - gap, gives / weeks);
    }

    /// How many days of the month before stand in its first week, when weeks start on `first`.
    internal static int DaysBefore(DateTime month, DayOfWeek first) => ((int)new DateTime(month.Year, month.Month, 1).DayOfWeek - (int)first + 7) % 7;

    public void Show(DateTime month, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks)
    {
        shown = (month, selected, marks);
        var firstWeekday = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek; // Windows' own setting, whatever Bloom's language
        int before = DaysBefore(month, firstWeekday);
        int weeks = (before + DateTime.DaysInMonth(month.Year, month.Month) + 6) / 7;

        if (days.Parent is SmoothBorder card) card.Child = null;
        else (days.Parent as Grid)?.Children.Remove(days);
        days.Children.Clear();
        if (days.ColumnDefinitions.Count == 0)
            for (int i = 0; i < 7; i++) days.ColumnDefinitions.Add(new ColumnDefinition());
        if (days.ActualHeight > 0) size = SizeFor(weeks);
        if (days.RowDefinitions.Count != weeks)
        {
            days.RowDefinitions.Clear();
            for (int w = 0; w < weeks; w++) days.RowDefinitions.Add(new RowDefinition());
        }

        var start = new DateTime(month.Year, month.Month, 1).AddDays(-before);
        Padding = new Thickness(LauncherSpace.Side, DayHead.Top - 1, LauncherSpace.Side, 14);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.Children.Add(Head(month));
        var names = new UniformGrid { Rows = 1, Margin = new Thickness(-Gap / 2, size.Small ? SmallNamesAbove : NamesAbove, -Gap / 2, size.Small ? SmallNamesBelow : NamesBelow) };
        for (int i = 0; i < 7; i++)
        {
            int day = ((int)firstWeekday + i) % 7;
            var name = Theme.T(Weekdays[day], TextSize.Small, Theme.P.TextFaint);
            name.Margin = new Thickness(Gap / 2 + size.Side + 2, 0, 0, 0);
            names.Children.Add(name);
        }
        Grid.SetRow(names, 1);
        root.Children.Add(names);

        days.Margin = new Thickness(-Gap / 2, 0, -Gap / 2, 0);
        for (int i = 0; i < weeks * 7; i++)
        {
            var day = start.AddDays(i);
            var cell = Cell(day, day.Month == month.Month, day == selected.Date, marks.TryGetValue(day, out var m) ? m : []);
            Grid.SetColumn(cell, i % 7);
            Grid.SetRow(cell, i / 7);
            days.Children.Add(cell);
        }
        Grid.SetRow(days, 2);
        root.Children.Add(days);
        Child = root;
    }

    private DockPanel Head(DateTime month)
    {
        var head = new DockPanel { Height = ActionButton.SmallHeight };
        var steps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        steps.Children.Add(Step(G.Left, Tr("지난달 (PgUp)", "Previous Month (PgUp)"), () => MonthStepped?.Invoke(-1)));
        var today = ActionButton.Make(Tr("오늘", "Today"), false, () => TodayClicked?.Invoke());
        today.Margin = new Thickness(4, 0, 4, 0);
        today.ToolTip = Tr("오늘로 (Home)", "Go to Today (Home)");
        steps.Children.Add(today);
        steps.Children.Add(Step(G.Right, Tr("다음 달 (PgDn)", "Next Month (PgDn)"), () => MonthStepped?.Invoke(1)));
        DockPanel.SetDock(steps, Dock.Right);
        head.Children.Add(steps);
        head.Children.Add(Theme.T(month.ToString(Tr("yyyy년 M월", "MMMM yyyy"), Culture), DayHead.TitleSize, Theme.P.Text, Theme.Semi));
        return head;
    }

    private static InvokeBorder Step(char glyph, string tip, Action click)
    {
        var b = new InvokeBorder(click) { Child = Theme.Glyph(glyph, TextSize.Least, Theme.P.TextDim), Width = 32, Height = ActionButton.SmallHeight, Role = () => Radii.Control(ActionButton.SmallHeight), ToolTip = tip };
        b.TakePointer(plane: true);
        return b;
    }

    private static void Pressed(FrameworkElement b, Action click) => b.MouseLeftButtonUp += (_, e) =>
    {
        click();
        e.Handled = true;
    };

    /// A day: its number, a mark for what has no room, then a chip per thing on it.
    private SmoothBorder Cell(DateTime day, bool inMonth, bool selected, List<DayMark> marks)
    {
        var p = Theme.P;
        bool today = day == DateTime.Today;
        int room = today ? size.TodayChips : size.Chips, chips = Math.Min(room, marks.Count);
        var top = new DockPanel { Height = today ? size.TodayLine : size.Line, Margin = new Thickness(2, 0, 2, 0) };
        // days still to come stand out from the ones gone by
        var ink = today ? p.Text : inMonth && day > DateTime.Today ? p.Text : p.TextFaint;
        var number = Theme.T(day.Day.ToString(CultureInfo.InvariantCulture), size.Number, ink, today ? Theme.Semi : Theme.Regular, false);
        if (today)
        {
            number.TextAlignment = TextAlignment.Center;
            top.Children.Add(new Border
            {
                Width = MonthCell.TodaySize,
                Height = MonthCell.TodaySize,
                CornerRadius = new CornerRadius(MonthCell.TodaySize / 2),
                Background = p.TileOn,
                Child = number,
                HorizontalAlignment = HorizontalAlignment.Left,
                ToolTip = Tr("오늘", "Today"),
            });
        }
        else top.Children.Add(number);
        if (marks.Count > chips)
        {
            // with no chip under it "+2" would read as part of the day's number: a dot says there is something
            FrameworkElement more = chips > 0
                ? Theme.T($"+{marks.Count - chips}", size.Small ? TextSize.Least : TextSize.Small, p.TextDim, ellipsis: false)
                : new Ellipse { Width = DotSize, Height = DotSize, Fill = p.TextDim, Opacity = marks.Exists(m => m.Hit) ? 1 : Missed };
            more.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(more);
        }
        var stack = new StackPanel();
        stack.Children.Add(top);
        for (int i = 0; i < chips; i++) stack.Children.Add(Chip(marks[i]));
        var rest = !inMonth ? Brushes.Transparent : p.Pane;
        var b = new SmoothBorder
        {
            Child = stack,
            Padding = new Thickness(size.Side, size.Top, size.Side, 0),
            CornerRadius = Radii.Row,
            Margin = new Thickness(Gap / 2),
            ClipToBounds = true,
            Background = selected ? p.PaneOn : rest,
            Cursor = Cursors.Hand,
            ToolTip = marks.Count > chips ? string.Join("\n", marks.ConvertAll(m => m.Label)) : null,
        };
        if (!selected)
        {
            b.MouseEnter += (_, _) => b.Background = p.PaneOver;
            b.MouseLeave += (_, _) => b.Background = rest;
        }
        Pressed(b, () => DayClicked?.Invoke(day));
        return b;
    }

    /// One thing on a day: its words on a small tile, faint when a search does not match it.
    private SmoothBorder Chip(DayMark mark)
    {
        return new SmoothBorder
        {
            Background = Theme.P.SegOn,
            CornerRadius = Radii.Control(size.Chip),
            Height = size.Chip,
            Padding = new Thickness(size.Small ? 5 : 8, 0, size.Small ? 4 : 6, 0),
            Margin = new Thickness(0, size.ChipGap, 0, 0),
            Opacity = mark.Hit ? 1 : Missed,
            Child = Theme.T(mark.Label, size.Small ? TextSize.Least : TextSize.Small, Theme.P.Text),
        };
    }
}
