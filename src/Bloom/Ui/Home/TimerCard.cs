using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A countdown on two lines, or on its own half plate. The time and ruler follow the same tick as a result row.
internal static class TimerCard
{
    private const double Low = 2 * HomeGrid.Module, LowNumber = 38, Top = 50, Caption = 48, LargeMost = 88;
    private const double WithMore = 240, WithEnd = 336, WithDay = 250, AfterTime = 18;
    private const double Button = 32, Add = 56, AddPad = 12, ButtonGap = 8, Gap = 12, Ruler = 12, LowRule = 59, RuleFoot = 31;
    private const double Name = 14, Small = 12.5;

    public static HomeBody Lay(Section s, HomeSpot at, List<TimerEntry> timers, bool large)
    {
        if (s.Items.Count == 0)
        {
            var none = Theme.T(Tr("알림 없음", "No reminders"), Name, Theme.P.TextFaint);
            return HomeBody.Of(new Border { Height = HomeGrid.Module, VerticalAlignment = VerticalAlignment.Top, Child = none });
        }
        int many = Math.Min(at.Rows / 2, timers.Count);
        bool split = many > 0 && at.Inner >= DayRows.Split;
        int next = split ? Math.Min(at.Rows / 2, timers.Count - many) : 0;
        bool big = many == 1 && at.Rows > 2 && (split || large && at.Rows <= 4 || timers.Count == s.Items.Count);
        double wide = split ? at.Middle - DayRows.HalfGap : at.Inner;
        double high = big ? at.Body : Low;
        double x = split ? at.Middle + DayRows.HalfGap : 0, y = split ? next * Low : high * many;
        int first = many + next;
        int shown = first < timers.Count ? 0 : Math.Min(s.Items.Count - first, (int)((at.Body - y) / HomeGrid.Module));
        for (int i = 0; i < first; i++)
        {
            var timer = timers[i];
            double width = i < many ? wide : at.Inner - x, height = i < many ? high : Low;
            s.Items[i].Data = (Func<ResultItem, Row>)(item => Of(item, timer, width, height));
        }
        Reminders(s, first, shown, at.Inner - x);
        return HomeBody.Of(first + shown, new DayRows(at, i => i < many ? DayRows.Line(0, i * high, wide, high)
            : i < first ? DayRows.Line(x, (i - many) * Low, at.Inner - x, Low)
            : DayRows.Line(x, y + (i - first) * HomeGrid.Module, at.Inner - x)));
    }

    /// `count` rows from `first` on: the times under each other, and what they are for on one line after the longest of them.
    public static void Reminders(Section s, int first, int count, double wide, double withDay = WithDay)
    {
        double tab = 0;
        for (int i = first; i < first + count; i++) tab = Math.Max(tab, Math.Ceiling(TextWidth.Of(s.Items[i].Subtitle ?? "", Small, Theme.Regular)) + AfterTime);
        Func<ResultItem, Row> make = item =>
        {
            var row = new Row(item, HomeGrid.Module) { Padding = new Thickness(0, 0, DayRows.Out, 0), ToolTip = item.Tip };
            row.Cells.ColumnDefinitions[0].Width = new GridLength(DayRows.Out);
            var time = Theme.T(item.Subtitle ?? "", Small, Theme.P.TextFaint);
            System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
            row.Add(time, new GridLength(tab));
            row.Add(Theme.T(item.Title, DayList.Name, Theme.P.Text), new GridLength(1, GridUnitType.Star));
            if (wide >= withDay) row.AddAccessory(Small, Theme.P.TextFaint);
            return row;
        };
        for (int i = first; i < first + count; i++) s.Items[i].Data = make;
    }

    private static Row Of(ResultItem item, TimerEntry timer, double wide, double high)
    {
        bool big = high > Low, more = wide >= WithMore;
        double addWide = Math.Max(Add, Math.Ceiling(TextWidth.Of(item.PrimaryLabel, Small, Theme.Regular)) + AddPad);
        var row = new Row(item, high)
        {
            Padding = new Thickness(DayRows.Out, 0, DayRows.Out, 0),
            ToolTip = Tip,
        };
        var body = new Grid();
        var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        row.CapPlace = keys;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (more)
        {
            var add = Press(Theme.T(item.PrimaryLabel, Small, Theme.P.Text), addWide, item.PrimaryLabel, item.Run!);
            add.Margin = new Thickness(0, 0, ButtonGap, 0);
            buttons.Children.Add(add);
        }
        buttons.Children.Add(Press(Theme.Glyph(G.Close, 12, Theme.P.TextDim), Button, Tr("취소", "Cancel"), () => Timers.Remove(timer.Id)));
        var face = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Height = big ? high - Caption : Top };
        DockPanel.SetDock(buttons, Dock.Right);
        face.Children.Add(buttons);
        var left = Figure.Of(Timers.LeftText(timer.Left), big ? Math.Min(Math.Min(high - Caption, LargeMost), wide / 3.2) : LowNumber, Theme.P.Text);
        var figure = Figure.Fitted(left);
        double hang = left.FontSize * 0.05;
        figure.Margin = new Thickness(-hang, 0, Gap, 0);
        var label = Theme.T(item.Title, Name, Theme.P.Text);
        var ends = Theme.T(item.Subtitle ?? "", Small, Theme.P.TextFaint);
        if (big)
        {
            face.Children.Add(figure);
            var foot = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Height = 18 };
            DockPanel.SetDock(ends, Dock.Right);
            ends.Margin = new Thickness(Gap, 0, 0, 0);
            ends.MaxWidth = wide * 0.65;
            foot.Children.Add(ends);
            foot.Children.Add(label);
            body.Children.Add(foot);
        }
        else
        {
            double free = wide - Button - (more ? addWide + ButtonGap : 0);
            figure.MaxWidth = Math.Max(0, Math.Min(free - Gap, free * 0.65));
            face.Children.Add(figure);
            var words = new StackPanel { Margin = new Thickness(0, 0, Gap, 0), VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(label);
            if (wide >= WithEnd) words.Children.Add(ends);
            face.Children.Add(words);
        }
        body.Children.Add(face);
        var bar = new GaugeBar(Ruler)
        {
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, (big ? high - RuleFoot : LowRule) - Ruler / 2, 0, 0),
        };
        body.Children.Add(bar);
        keys.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(keys);
        void Tick()
        {
            Figure.Set(left, Timers.LeftText(timer.Left));
            bar.Share = TimerWords.Share(timer);
        }
        Tick();
        row.Tick = Tick;
        HomeCard.Dress(row, body, Brushes.Transparent);
        return row;
    }

    private static InvokeBorder Press(TextBlock label, double width, string tip, Action run)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var hit = new InvokeBorder(run)
        {
            Background = Theme.P.Btn,
            Width = width,
            Height = Button,
            Child = label,
            ToolTip = tip,
            CornerRadius = Radii.Control(Button),
        };
        hit.TakePointer();
        hit.MouseEnter += (_, _) => hit.Background = Theme.P.BtnHover;
        hit.MouseLeave += (_, _) => hit.Background = Theme.P.Btn;
        return hit;
    }

    public static string Tip => Tr("Enter를 누르면 5분 늘어나고, 취소는 Ctrl+K에서 할 수 있습니다", "Enter adds 5 minutes. Cancel is under Ctrl+K");
}
