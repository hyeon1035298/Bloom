using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A real result row, so Tab, Enter, the numbered shortcuts and the action menu all address the same occurrence.
internal static class CalendarCard
{
    internal const double Height = 88;

    public static Row Make(ResultItem item, TimerEntry entry, bool lead, DateTime day, Launcher window)
    {
        var p = Theme.P;
        bool timer = entry.Kind == "timer";
        var due = entry.DueAt;
        string when = timer ? TimerWords.Ends(due) : TimerWords.When(entry);
        string description = $"{entry.Label}, {when}";
        var row = new Row(item, Height)
        {
            Margin = DayHead.CardMargin,
            Padding = default,
            ToolTip = description,
        };
        AutomationProperties.SetName(row, description);

        var status = Theme.Label(timer ? Tr("진행 중", "In progress") : TimerWords.Away(entry.Left),
            TextSize.Least, timer ? p.AccentText : p.Warn, Theme.Medium, inBorder: true);
        var tag = new SmoothBorder
        {
            Role = () => Radii.Key,
            Child = status,
            Height = 19,
            Padding = new Thickness(6, 0, 6, 0),
            Background = p.Tile,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(tag, Dock.Right);
        var top = new DockPanel { Height = 20, Children = { tag, Theme.Label(entry.Label, TextSize.Note, p.Text, Theme.Semi, ellipsis: true) } };
        DockPanel.SetDock(top, Dock.Top);

        var more = Theme.Glyph(G.Several, TextSize.Note, p.TextDim);
        var shortcut = Keys.Caps("Ctrl+K", KeyTone.OnTile);
        var menu = new InvokeBorder(() => row.RightClicked?.Invoke())
        {
            Child = new Grid { Children = { more, shortcut } },
            MinWidth = 26,
            Height = 24,
            Role = () => Radii.Control(24),
            ToolTip = Tr("더보기", "More") + " (Ctrl+K)",
            Margin = new Thickness(6, 0, 0, 0),
        };
        AutomationProperties.SetName(menu, Tr("더보기", "More"));
        AutomationProperties.SetAcceleratorKey(menu, "Ctrl+K");
        menu.TakePointer(plane: true);
        var keys = new Grid { Children = { menu } };
        (row.CapPlace, row.CapOver) = (keys, menu);
        DockPanel.SetDock(keys, Dock.Right);
        var icon = Theme.Glyph(timer ? G.Stopwatch : G.Bell, 14, timer ? p.AccentText : p.Warn);
        icon.Margin = new Thickness(0, 0, 6, 0);
        var bottom = new DockPanel { Height = 24, Children = { keys, icon } };
        DockPanel.SetDock(bottom, Dock.Bottom);
        if (timer)
        {
            var left = Theme.Label(Timers.LeftText(entry.Left), TextSize.Small, p.Text, Theme.Medium);
            Typography.SetNumeralAlignment(left, FontNumeralAlignment.Tabular);
            left.Margin = new Thickness(0, 0, 12, 0);
            var progress = GaugeBar.Compact(TimerWords.Share(entry));
            progress.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(left);
            bottom.Children.Add(progress);
            row.Tick = () =>
            {
                left.Text = Timers.LeftText(entry.Left);
                progress.Share = TimerWords.Share(entry);
            };
        }
        else
        {
            var label = Theme.Label(Tr("알림", "Reminder"), TextSize.Small, p.TextDim, Theme.Medium, ellipsis: true);
            if (due.Date == day) bottom.Children.Add(label);
            else
            {
                var go = new InvokeBorder(() => window.PickCalendarDay(due.Date))
                {
                    ToolTip = due.ToString("D", Culture),
                    Role = () => Radii.Control(24),
                    Child = new DockPanel { Children = { Theme.Glyph(G.Right, 10, p.TextDim), label } },
                };
                label.Text = due.ToString(Tr("M월 d일 dddd", "dddd, MMM d"), Culture);
                label.Margin = new Thickness(5, 0, 0, 0);
                go.TakePointer(plane: true);
                bottom.Children.Add(go);
            }
            row.Tick = () =>
            {
                string away = TimerWords.Away(entry.Left);
                if (status.Text != away) status.Text = away;
            };
        }

        var note = Theme.Label(when, TextSize.Small, p.TextDim, ellipsis: true);
        note.Margin = new Thickness(0, 1, 0, 4);
        var card = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(13, 10, 13, 8),
            Child = new DockPanel { Children = { top, bottom, note } },
        };
        // A press on the main countdown selects it; only its explicit actions extend the timer.
        if (lead) card.MouseLeftButtonUp += (_, e) =>
        {
            window.SelectRow(item.Id);
            e.Handled = true;
        };
        CardRow.Fill(row, card);
        return CardRow.Dress(row, chosen =>
        {
            if (!chosen && row.IsMouseOver) row.Background = p.PaneOver;
            // The shortcut belongs to the selected result, not every card on the screen.
            shortcut.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
            more.Visibility = chosen ? Visibility.Collapsed : Visibility.Visible;
        });
    }
}
