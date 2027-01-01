using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// The clock and a heading with today's date share a minute hand, stopped while no such block shows.
internal sealed class DayClock : Grid
{
    private const double Low = 36, Largest = 132, ClockGap = 12, TailGap = 12, Suffix = 14;
    private static readonly HashSet<DayClock> Shown = [];
    private static readonly DispatcherTimer Hand = new(DispatcherPriority.Background);
    private readonly TextBlock number, tail;
    private readonly Run? digits, suffix;
    private readonly bool heading, low;
    private readonly string? title, detail;
    private readonly double wide;
    private DateTime date;

    public static HomeSpec Sizes(bool heading) => heading ? HomeSpec.Of([0, 1], 72) : HomeSpec.Between(1, 11, 5, 112).UpTo(4);

    static DayClock() => Hand.Tick += (_, _) =>
    {
        foreach (var clock in Shown) clock.Update();
        Next();
    };

    private static void Next()
    {
        var now = DateTime.Now;
        Hand.Interval = now.Date.AddMinutes(Math.Floor(now.TimeOfDay.TotalMinutes) + 1) - now;
    }

    public DayClock(HomeSpot at, HomeWidget w)
    {
        (heading, title, detail, wide) = (w.Key == "heading", w.Heading, w.HeadingTail, at.Inner);
        double height = HomeGrid.High(at.Rows + 1);
        Margin = new Thickness(HomeSpot.Side, (int)at.Head * HomeGrid.Module, HomeSpot.Side, 0);
        low = at.Rows == 1;
        if (heading)
        {
            double size = at.Rows == 0 ? 18 : 28;
            number = Theme.T("", size, Theme.P.Text, Theme.Semi);
            number.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            number.LineHeight = at.Rows == 0 ? 24 : 38;
            number.Margin = new Thickness(at.Rows == 0 ? 0 : -1, 0, 0, 0);
            Children.Add(number);
            tail = number;
        }
        else
        {
            double size = low ? Low : Math.Min(Largest, Math.Min(height / 2, at.Wide / 2.7));
            number = Theme.T("", size, Theme.P.Text, FontWeight.FromOpenTypeWeight(350), false);
            number.LineHeight = size;
            number.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            Typography.SetNumeralAlignment(number, FontNumeralAlignment.Proportional);
            // morning or afternoon on the digits' own baseline
            number.Inlines.Add(digits = new Run());
            number.Inlines.Add(suffix = new Run { FontSize = Suffix, FontWeight = Theme.Regular, Foreground = Theme.P.TextDim });
            var time = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-size * 0.05, 0, 0, 0),
                Child = number,
                MaxWidth = Math.Max(1, wide),
            };
            double small = low ? Suffix : Math.Clamp(size / 6, Suffix, 20);
            tail = Theme.T("", small, Theme.P.TextDim);
            tail.LineHeight = small * 1.5;
            tail.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            tail.Margin = low ? new Thickness(ClockGap, 0, 0, 0) : new Thickness(0, size * 0.06, 0, 0);
            if (low) tail.SizeChanged += (_, _) => FitDate();
            var both = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            if (!low) DockPanel.SetDock(time, Dock.Top);
            both.Children.Add(time);
            both.Children.Add(tail);
            Children.Add(both);
        }
        Update();
        if (heading && detail is not null) return;
        IsVisibleChanged += (_, _) => Showing(IsVisible);
        Unloaded += (_, _) => Showing(false);
        Loaded += (_, _) => Showing(IsVisible);
    }

    private void Showing(bool visible)
    {
        if (visible && Shown.Add(this))
        {
            Update();
            if (Shown.Count == 1)
            {
                Next();
                Hand.Start();
            }
        }
        else if (!visible && Shown.Remove(this) && Shown.Count == 0) Hand.Stop();
    }

    /// The remaining width changes with the digits, even on a clock that stays the same size.
    private void FitDate()
    {
        bool fits = tail.ActualWidth >= TextWidth.Of(tail.Text, tail.FontSize, tail.FontWeight);
        tail.Visibility = fits ? Visibility.Visible : Visibility.Hidden;
        ToolTip = fits ? null : tail.Text;
        AutomationProperties.SetHelpText(number, fits ? "" : tail.Text);
    }

    private void Update()
    {
        var now = DateTime.Now;
        if (!heading)
        {
            var culture = CultureInfo.CurrentCulture;
            bool twelve = culture.DateTimeFormat.ShortTimePattern.Contains('h');
            digits!.Text = now.ToString(twelve ? "h:mm" : "HH:mm", culture);
            suffix!.Text = twelve ? "\u2002" + now.ToString("tt", Lang.Culture) : "";
        }
        if (date == now.Date) return;
        date = now.Date;
        string day = date.ToString(Tr("M월 d일 dddd", "dddd, MMM d"), Lang.Culture);
        if (!heading)
        {
            tail.Text = day;
            if (low) FitDate();
            return;
        }
        string first = title ?? Tr("오늘", "Today"), last = detail ?? day;
        number.Text = first;
        const double small = Row.HomeRest;
        if (last.Length == 0 || TextWidth.Of(first, number.FontSize, Theme.Semi) + TailGap + TextWidth.Of(last, small, Theme.Regular) > wide) return;
        number.Inlines.Add(new Run("\u2003") { FontSize = TailGap });
        number.Inlines.Add(new Run(last) { FontSize = small, FontWeight = Theme.Regular, Foreground = Theme.P.TextFaint });
    }
}
