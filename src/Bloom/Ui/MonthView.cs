using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The two calendar grids share the selected occurrence range, Windows' first weekday and one set of controls.
/// Changing the view alone never rebuilds the launcher's list or resets its selection.
internal sealed partial class MonthView : SmoothBorder
{
    private static readonly string[] Weekdays = { Tr("일", "Sun"), Tr("월", "Mon"), Tr("화", "Tue"), Tr("수", "Wed"), Tr("목", "Thu"), Tr("금", "Fri"), Tr("토", "Sat") };

    public Action<DateTime>? DayClicked;
    public Action<int>? MonthStepped;
    public Action? TodayClicked;

    private const double DotSize = 5, Missed = 0.35, WeekdayHeight = 28, TableGap = 9, FrameLine = 1;
    private (DateTime month, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks)? shown;
    internal bool Week { get; private set; }

    internal void SetWeek(bool week)
    {
        if (Week == week) return;
        Week = week;
        if (shown is { } s) Show(s.month, s.selected, s.marks);
    }

    internal static DateTime WeekStart(DateTime day, DayOfWeek first) =>
        day.Date.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));

    internal static int DaysBefore(DateTime month, DayOfWeek first)
    {
        var start = new DateTime(month.Year, month.Month, 1);
        return (start - WeekStart(start, first)).Days;
    }

    public void Show(DateTime month, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks)
    {
        shown = (month, selected.Date, marks);
        var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var table = Week ? WeekTable(WeekStart(selected, first), selected.Date, marks)
            : MonthTable(month, selected.Date, marks, first);
        var frame = new SmoothBorder
        {
            Role = () => Radii.Card,
            BorderBrush = Theme.P.Line,
            BorderThickness = new Thickness(FrameLine),
            Margin = new Thickness(0, TableGap, 0, 0),
            Child = table,
        };
        table.SizeChanged += (_, _) => table.Clip = SmoothBorder.Shape(new Rect(table.RenderSize), Radii.Grown(frame.CornerRadius, -FrameLine));
        var head = Head(month);
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, frame } };
    }

    private DockPanel Head(DateTime month)
    {
        var p = Theme.P;
        var head = new DockPanel { Height = ActionButton.SmallHeight };
        var steps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        steps.Children.Add(Step(-1));
        steps.Children.Add(Step(1));
        DockPanel.SetDock(steps, Dock.Right);
        head.Children.Add(steps);
        var today = ActionButton.Make(Tr("오늘", "Today"), false, () => TodayClicked?.Invoke());
        today.Margin = new Thickness(0, 0, 8, 0);
        today.ToolTip = Tr("오늘로 (Home)", "Go to Today (Home)");
        head.Children.Add(today);

        var period = new Segmented([("month", Tr("월", "Month")), ("week", Tr("주", "Week"))],
            Week ? "week" : "month", form: SegmentedForm.Well)
        {
            ToolTip = "Ctrl+Tab",
            Margin = new Thickness(0, 0, 10, 0),
            MinWidth = 94,
        };
        period.Fill();
        period.Picked += value => SetWeek(value == "week");
        AutomationProperties.SetAcceleratorKey(period, "Ctrl+Tab");
        head.Children.Add(period);

        var icon = Theme.Glyph(G.Calendar, 14, p.TextDim);
        icon.Margin = new Thickness(3, 0, 7, 0);
        head.Children.Add(icon);
        string full = month.ToString(Tr("yyyy년 M월", "MMMM yyyy"), Culture);
        var date = Theme.Label(full, TextSize.Note, p.Text, Theme.Medium, ellipsis: true);
        date.ToolTip = full;
        head.Children.Add(date);
        head.SizeChanged += (_, e) =>
        {
            bool tight = e.NewSize.Width < 398;
            icon.Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
            date.Text = tight ? month.ToString("yyyy.MM", CultureInfo.InvariantCulture) : full;
        };
        return head;
    }

    private InvokeBorder Step(int delta)
    {
        bool back = delta < 0;
        string tip = Week
            ? (back ? Tr("이전", "Previous") + " (Ctrl+←)" : Tr("다음", "Next") + " (Ctrl+→)")
            : (back ? Tr("지난달 (PgUp)", "Previous Month (PgUp)") : Tr("다음 달 (PgDn)", "Next Month (PgDn)"));
        var b = new InvokeBorder(() =>
        {
            if (Week && shown is { } s) DayClicked?.Invoke(s.selected.AddDays(delta * 7));
            else MonthStepped?.Invoke(delta);
        })
        {
            Child = Theme.Glyph(back ? G.Left : G.Right, TextSize.Least, Theme.P.TextDim),
            Width = 28,
            Height = 28,
            Margin = new Thickness(6, 0, 0, 0),
            Role = () => Radii.Control(28),
            ToolTip = tip,
        };
        ButtonLook.Chip(b);
        b.TakePointer();
        return b;
    }
}
