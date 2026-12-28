using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    private Section WeekBlock(List<TimerEntry> waiting)
    {
        var today = DateTime.Today;
        var events = Timers.Between(waiting, today, today.AddDays(7)).ToList();
        var block = new Section(Tr("이번 주", "This week"))
        {
            Open = () => host.Window.OpenCalendar(today),
            Choice = () => Section2.Adder(Tr("새 알림", "New reminder"), DayTitle(today), () => NewReminder(today)),
            Size = wide => WeekStrip.Size(wide, events),
        };
        block.WidgetKey = WeekKey(today, events);
        (bool Across, int Lines)? picked = null;
        void Pick(HomeSpot at)
        {
            var (across, _, lines) = WeekStrip.Shape(at.Inner, at.Rows);
            if (picked == (across, lines)) return;
            picked = (across, lines);
            block.Items.Clear();
            // The strip reads straight through the week. In columns each day has its own limit.
            var visible = across ? events.GroupBy(e => e.DueAt.Date).SelectMany(day => day.Take(lines)) : events.Take(lines);
            foreach (var e in visible) block.Items.Add(ReminderLine(e));
        }
        block.PickRows = Pick;
        block.Lay = at =>
        {
            Pick(at); // editing and drawer pictures have no kept block
            return WeekStrip.Lay(block, at, today, events, NewReminder);
        };
        return block;
    }

    /// The day strip can change at midnight or with a reminder beyond the last row in the launcher's key.
    internal static string WeekKey(DateTime today, List<TimerEntry> events)
    {
        var key = new StringBuilder().Append(today.Date.Ticks);
        foreach (var e in events)
            key.Append('|').Append(e.Due).Append(':').Append(TimerWords.Marked(e));
        return key.ToString();
    }

    /// A day fixes the date. Asking for the time last lets the check use the moment the reminder is submitted.
    private void NewReminder(DateTime day)
    {
        var form = new FormSpec { Title = Tr("새 알림", "New reminder") };
        form.Fields.Add(new FormField { Label = Tr("내용", "Content"), Hint = DayTitle(day) });
        var next = day == DateTime.Today ? DateTime.Now.AddMinutes(30) : day.AddHours(9);
        if (next.Date > day) next = day.AddDays(1).AddMinutes(-1);
        DateTime due = default;
        form.Fields.Add(new FormField
        {
            Label = DayTitle(day),
            Hint = Tr("시각", "Time"),
            Value = TimerWords.Clock(next),
            Check = value =>
            {
                if (!TimeOnly.TryParse(value, out var time)) return (null, Tr("시간을 읽지 못했습니다", "Could not read a time"));
                due = day + time.ToTimeSpan();
                if (TimeZoneInfo.Local.IsInvalidTime(due)) return (null, Tr("시간을 읽지 못했습니다", "Could not read a time"));
                return due > DateTime.Now ? (TimerWords.Clock(due), null) : (null, Tr("다가올 시각을 입력하세요", "Type a time that is still ahead"));
            },
        });
        form.Done = f =>
        {
            Timers.Add("reminder", f[0], due);
            host.Window.OpenCalendar(day);
        };
        host.Window.StartForm(form);
    }
}
