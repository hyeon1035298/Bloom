using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class MonthView
{
    private Grid MonthTable(DateTime month, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks,
        DayOfWeek first)
    {
        int before = DaysBefore(month, first);
        int weeks = (before + DateTime.DaysInMonth(month.Year, month.Month) + 6) / 7;
        var start = new DateTime(month.Year, month.Month, 1).AddDays(-before);
        var p = Theme.P;
        var table = new Grid();
        table.RowDefinitions.Add(new RowDefinition { Height = new GridLength(WeekdayHeight) });
        table.RowDefinitions.Add(new RowDefinition());
        var names = new UniformGrid { Rows = 1 };
        for (int i = 0; i < 7; i++)
        {
            int index = ((int)first + i) % 7;
            var label = Theme.Label(Weekdays[index], TextSize.Small, index is 0 or 6 ? p.TextFaint : p.TextDim, ellipsis: true);
            label.TextAlignment = TextAlignment.Center;
            names.Children.Add(label);
        }
        table.Children.Add(names);
        var days = new UniformGrid { Columns = 7, Rows = weeks };
        Grid.SetRow(days, 1);
        table.Children.Add(days);
        // Measure the actual grid, not its previous heading. Only replace the cells on crossing a size threshold.
        MonthCell? last = null;
        days.SizeChanged += (_, e) => Draw(MonthCell.For(e.NewSize.Height / weeks, 0, e.NewSize.Width / 7));
        Draw(ActualHeight <= 0 ? MonthCell.Tall :
            MonthCell.For((ActualHeight - Padding.Top - Padding.Bottom - ActionButton.SmallHeight - 2 * FrameLine - TableGap - WeekdayHeight) / weeks,
                0, (ActualWidth - Padding.Left - Padding.Right - 2 * FrameLine) / 7));
        return table;

        void Draw(MonthCell size)
        {
            if (size == last) return;
            last = size;
            days.Children.Clear();
            for (int i = 0; i < weeks * 7; i++)
            {
                DateTime day = start.AddDays(i);
                var items = marks.GetValueOrDefault(day) ?? [];
                bool chosen = day == selected;
                var face = DateFace(day, day.Month == month.Month, chosen, items, size);
                days.Children.Add(new Border
                {
                    BorderBrush = p.Line,
                    BorderThickness = new Thickness(i % 7 == 0 ? 0 : 1, 1, 0, 0),
                    Child = DaySurface(day, chosen, items, face),
                });
            }
        }
    }

    private static FrameworkElement DateFace(DateTime day, bool inMonth, bool selected, List<DayMark> marks, MonthCell size)
    {
        var p = Theme.P;
        bool today = day == DateTime.Today, contrast = selected && p.ContrastTheme;
        var ink = contrast ? p.MainInk : today ? p.AccentText : selected ? p.Text :
            !inMonth ? p.TextFaint : day < DateTime.Today ? p.TextDim : p.Text;
        var number = Theme.Label(day.Day.ToString(CultureInfo.InvariantCulture), size.Number, ink, today || selected ? Theme.Semi : Theme.Regular);
        number.TextAlignment = TextAlignment.Center;
        number.Height = size.Line;
        if (today) number.ToolTip = Tr("오늘", "Today");

        int room = today ? size.TodayChips : size.Chips;
        if (room == 0)
        {
            var compact = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (size.Tight) compact.Orientation = Orientation.Horizontal;
            compact.Children.Add(number);
            var dots = new StackPanel { Height = DotSize + 1, Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < Math.Min(size.Tight ? 1 : 3, marks.Count); i++)
            {
                var dot = Dot(marks[i], contrast);
                dot.Margin = new Thickness(size.Tight ? 2 : 1, 0, 1, 0);
                dot.Opacity = marks[i].Hit ? 1 : Missed;
                dots.Children.Add(dot);
            }
            compact.Children.Add(dots);
            return compact;
        }

        int count = Math.Min(room, marks.Count);
        var stack = new StackPanel { Margin = new Thickness(size.Side, size.Top, size.Side, 0) };
        var line = new DockPanel { Height = size.Line };
        number.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(number, Dock.Right);
        line.Children.Add(number);
        if (marks.Count > count) line.Children.Add(Theme.T($"+{marks.Count - count}", TextSize.Least, contrast ? p.MainInk : p.TextDim));
        stack.Children.Add(line);
        for (int i = 0; i < count; i++)
        {
            var row = MarkLine(marks[i], contrast, size.ShowTime);
            row.Height = size.Chip;
            row.Margin = new Thickness(0, size.ChipGap, 0, 0);
            stack.Children.Add(row);
        }
        return stack;
    }

    private static Ellipse Dot(DayMark mark, bool contrast) => new()
    {
        Width = DotSize,
        Height = DotSize,
        Margin = new Thickness(0, 0, 4, 0),
        Fill = contrast ? Theme.P.MainInk : mark.Deadline ? Theme.P.Warn : Theme.P.Accent,
    };

    private static DockPanel MarkLine(DayMark mark, bool contrast, bool time)
    {
        var p = Theme.P;
        var row = new DockPanel { Opacity = mark.Hit ? 1 : Missed };
        row.Children.Add(Dot(mark, contrast));
        if (time)
        {
            var clock = Theme.Label(TimerWords.Clock(mark.DueAt), TextSize.Least, contrast ? p.MainInk : p.TextDim);
            clock.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(clock, Dock.Right);
            row.Children.Add(clock);
        }
        row.Children.Add(Theme.Label(mark.Label, TextSize.Least, contrast ? p.MainInk : p.Text, ellipsis: true));
        return row;
    }

    // The whole date, including empty space and times, is one target. Its name includes entries not visible at this size.
    private InvokeBorder DaySurface(DateTime day, bool selected, List<DayMark> marks, FrameworkElement face)
    {
        var p = Theme.P;
        bool weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var rest = selected ? (p.ContrastTheme ? p.Main : p.AccentSoft) : weekend ? p.Tile : Brushes.Transparent;
        string description = day.ToString("D", Culture);
        if (marks.Count > 0) description += "\n" + string.Join("\n", marks.ConvertAll(m => $"{TimerWords.Clock(m.DueAt)}  {m.Label}"));
        var tile = new InvokeBorder(() => DayClicked?.Invoke(day))
        {
            IsOn = () => selected,
            Background = rest,
            CornerRadius = selected ? Radii.Key : default,
            BorderThickness = new Thickness(1),
            BorderBrush = selected ? p.Accent : Brushes.Transparent,
            ClipToBounds = true,
            ToolTip = description,
            Child = face,
        };
        AutomationProperties.SetName(tile, description);
        ButtonPress.On(tile, over => tile.Background = over && !selected ? p.Hover : rest);
        tile.TakePointer();
        return tile;
    }
}
