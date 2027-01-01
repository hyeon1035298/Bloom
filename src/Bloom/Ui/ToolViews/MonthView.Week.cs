using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class MonthView
{
    private const int BandHours = 3;

    // The usual view starts at nine. A night or morning reminder expands the actual week, not every week
    // of a month that happens to contain one. Each band includes its first minute, never the next band's.
    internal static int FirstHour(DateTime start, IReadOnlyDictionary<DateTime, List<DayMark>> marks)
    {
        int first = 9;
        for (int i = 0; i < 7; i++)
            if (marks.TryGetValue(start.AddDays(i), out var day))
                foreach (var mark in day) first = Math.Min(first, mark.DueAt.Hour / BandHours * BandHours);
        return first;
    }

    private Grid WeekTable(DateTime start, DateTime selected, IReadOnlyDictionary<DateTime, List<DayMark>> marks)
    {
        var p = Theme.P;
        int first = FirstHour(start, marks);
        int bands = (24 - first) / BandHours;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var times = new UniformGrid
        {
            Columns = 1,
            Rows = bands,
            Margin = new Thickness(6, WeekdayHeight + 1, 7, 1),
        };
        for (int hour = first; hour < 24; hour += BandHours)
        {
            var time = Theme.T($"{hour:00}:00", TextSize.Least, p.TextFaint);
            time.VerticalAlignment = VerticalAlignment.Top;
            time.Margin = new Thickness(0, 2, 0, 0);
            times.Children.Add(time);
        }
        grid.Children.Add(times);

        for (int i = 0; i < 7; i++)
        {
            var day = start.AddDays(i);
            var items = marks.GetValueOrDefault(day) ?? [];
            bool chosen = day == selected, contrast = chosen && p.ContrastTheme;
            var ink = contrast ? p.MainInk : day == DateTime.Today ? p.AccentText : chosen ? p.Text : p.TextDim;
            string date = day.Day.ToString(CultureInfo.InvariantCulture);
            var name = Theme.Label($"{date}  {Weekdays[(int)day.DayOfWeek]}", TextSize.Small, ink, chosen ? Theme.Semi : Theme.Regular);
            name.TextAlignment = TextAlignment.Center;
            name.Height = WeekdayHeight;
            name.SizeChanged += (_, e) =>
            {
                name.Text = e.NewSize.Width < 50 ? date : $"{date}  {Weekdays[(int)day.DayOfWeek]}";
            };
            DockPanel.SetDock(name, Dock.Top);
            var slots = new UniformGrid { Columns = 1, Rows = bands };
            var byBand = items.ToLookup(m => (m.DueAt.Hour - first) / BandHours);
            for (int band = 0; band < bands; band++)
            {
                var line = new Border { BorderBrush = p.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
                if (byBand.Contains(band)) FillBand(line, byBand[band].ToList(), contrast);
                slots.Children.Add(line);
            }
            var column = new Border
            {
                BorderBrush = p.Line,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = DaySurface(day, chosen, items, new DockPanel { Children = { name, slots } }),
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(column, i + 1);
            grid.Children.Add(column);
        }
        return grid;
    }

    /// Each occupied slot chooses between two short rows, one named event with a clock, or a mark.
    /// The agenda always has the complete list, including collisions within one band.
    private static void FillBand(Border slot, List<DayMark> items, bool contrast)
    {
        var p = Theme.P;
        var first = items[0];
        var ink = contrast ? p.MainInk : p.Text;
        (bool dot, bool tall, bool wide, bool time)? layout = null;
        slot.SizeChanged += (_, e) =>
        {
            double width = e.NewSize.Width, height = e.NewSize.Height;
            bool dot = width < 49 || height < 24, tall = height >= 48, wide = width >= 70, time = width >= 104;
            if (layout == (dot, tall, wide, time)) return;
            layout = (dot, tall, wide, time);
            if (dot)
            {
                var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                foreach (var item in items.Take(3))
                {
                    var mark = Dot(item, contrast);
                    mark.Margin = new Thickness(1, 0, 1, 0);
                    mark.Opacity = item.Hit ? 1 : Missed;
                    dots.Children.Add(mark);
                }
                slot.Child = dots;
                return;
            }

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (!wide)
            {
                var clock = Theme.Label(TimerWords.Clock(first.DueAt), TextSize.Least, ink);
                clock.TextAlignment = TextAlignment.Center;
                clock.Opacity = first.Hit ? 1 : Missed;
                stack.Children.Add(clock);
            }
            else
            {
                var line = MarkLine(first, contrast, time && (!tall || items.Count > 1));
                line.Height = 17;
                stack.Children.Add(line);
            }

            if (tall)
            {
                if (items.Count == 1 && wide)
                {
                    var clock = Theme.Label(TimerWords.Clock(first.DueAt), TextSize.Least, contrast ? p.MainInk : p.TextDim);
                    clock.Height = 17;
                    clock.Margin = new Thickness(DotSize + 4, 0, 0, 0);
                    clock.Opacity = first.Hit ? 1 : Missed;
                    stack.Children.Add(clock);
                }
                else if (items.Count == 2 && wide)
                {
                    var second = MarkLine(items[1], contrast, time);
                    second.Height = 17;
                    stack.Children.Add(second);
                }
                else if (items.Count > 1)
                    stack.Children.Add(Theme.T($"+{items.Count - 1}", TextSize.Least, ink));
            }
            slot.Child = new SmoothBorder
            {
                Role = () => Radii.Row,
                Background = contrast ? p.Main : first.Deadline ? p.Pane : p.AccentSoft,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 1, 3, 1),
                Padding = new Thickness(wide ? 6 : 1, tall ? 5 : 2, wide ? 6 : 1, tall ? 5 : 2),
                Child = stack,
            };
        };
    }
}
