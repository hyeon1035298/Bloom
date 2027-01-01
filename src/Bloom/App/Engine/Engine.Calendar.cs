using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The calendar: Bloom's reminders and timers as a month or week with an agenda for the chosen day: what is on it,
/// what comes after it and how to add one. A typed line lists every matching reminder by day instead and dims the rest
/// in the month; one the timer view would understand offers to add it, on the chosen day when it names none.
internal sealed partial class Engine
{
    /// How many of the reminders after the chosen day show.
    private const int NextShown = 3;

    private static bool CalHit(Query q, TimerEntry e) => q.IsEmpty || Matcher.Score(q, new MatchTarget(e.Label)) > 0;

    /// A month's marks also cover every week that can be selected in it.
    public static Dictionary<DateTime, List<Ui.DayMark>> CalendarMarks(string text, DateTime? month = null)
    {
        var q = new Query(text);
        var marks = new Dictionary<DateTime, List<Ui.DayMark>>();
        var shown = month ?? DateTime.Today;
        var first = new DateTime(shown.Year, shown.Month, 1);
        // The first and last weeks can include up to six days of the adjacent month.
        foreach (var e in Timers.Between(Timers.Waiting, first.AddDays(-6), first.AddMonths(1).AddDays(6)))
        {
            var day = e.DueAt.Date;
            if (!marks.TryGetValue(day, out var list)) marks[day] = list = new();
            list.Add(new Ui.DayMark(TimerWords.Marked(e), e.Kind == "reminder", CalHit(q, e), e.DueAt));
        }
        // Between already orders by due time. Keep that order within both groups of search results.
        if (!q.IsEmpty)
            foreach (var day in marks.Keys.ToArray())
                marks[day] = marks[day].OrderByDescending(mark => mark.Hit).ToList();
        return marks;
    }

    public List<Section> CalendarView(string text, DateTime pick)
    {
        var q = new Query(text);
        return q.IsEmpty ? CalendarDay(pick.Date) : CalendarTyped(text, q, pick.Date);
    }

    private List<Section> CalendarTyped(string text, Query q, DateTime pick)
    {
        var sections = new List<Section>();
        if (TimeParse.Read(text, timerField: true, pick) is { } ask)
        {
            var add = StartTimerItem(ask, true);
            if (!ask.Passed) add.Run = () => StartAsked(ask, due => host.Window.OpenCalendar(due.Date)); // stays here, on its day
            sections.Add(new Section(Tr("새로 시작", "Start New")) { Items = { add } });
        }
        var hits = Timers.Waiting.Where(e => CalHit(q, e)).ToList();
        foreach (var g in hits.GroupBy(e => e.DueAt.Date))
        {
            var s = new Section(DayTitle(g.Key), DayFrom(g.Key));
            foreach (var e in g) s.Items.Add(SoonItem(e));
            sections.Add(s);
        }
        if (sections.Count == 0) sections.Add(new Section(null) { Empty = new(G.Calendar, Tr("검색된 알림 없음", "No matching reminders")) });
        return sections;
    }

    private List<Section> CalendarDay(DateTime day)
    {
        var waiting = Timers.Waiting.SelectMany(t => t.FromDay(day, NextShown + 1)).OrderBy(t => t.Due).ToList();
        var on = waiting.Where(e => e.DueAt.Date == day).ToList();
        string about = on.Count switch
        {
            0 => DayFrom(day), // the row under it says there is nothing
            1 => Tr($"{DayFrom(day)} 알림 1개", $"{DayFrom(day)}, 1 reminder"),
            _ => Tr($"{DayFrom(day)} 알림 {on.Count}개", $"{DayFrom(day)}, {on.Count} reminders"),
        };
        var agenda = new Ui.DayHead(day, DayTitle(day), about, d => host.Window.PickCalendarDay(d));
        var here = new Section(null) { Place = agenda.In };
        if (on.Find(e => e.Kind == "timer") is { } timer)
        {
            here.Items.Add(Card(timer, lead: true));
            on.Remove(timer);
        }
        foreach (var e in on) here.Items.Add(Card(e));
        if (here.Items.Count == 0) here.Empty = new(G.Calendar, Tr("이 날짜의 알림 없음", "No reminders for this date"));
        var sections = new List<Section> { here };

        // Keep the two sections distinct: Enter on an empty date must not change a future reminder.
        var next = new Section(Tr("다음 알림", "Next reminders")) { Place = agenda.After };
        foreach (var e in waiting.Where(e => e.DueAt.Date > day).Take(NextShown)) next.Items.Add(Card(e));
        sections.Add(next);
        // the first takes the chosen day, the second names its own; on a day that is over the first would start nothing
        if (Timers.Current.Items.Count == 0)
            sections.Add(TypedSamples(Lang.En ? ["15:30 meeting", "friday 9am upload"] : ["15:30 회의", "금요일 9시 업로드"], t => Ui.ViewBoard.Under(t), plus: true, picked: day));
        return sections;

        ResultItem Card(TimerEntry entry, bool lead = false)
        {
            var result = lead ? TimerItem(entry) : SoonItem(entry, twoLines: false);
            result.Data = (Func<ResultItem, Ui.Row>)(item => Ui.CalendarCard.Make(item, entry, lead, day, host.Window));
            return result;
        }
    }

    /// "12월 22일 화요일".
    private static string DayTitle(DateTime d) => d.ToString(Tr("M월 d일 dddd", "dddd, MMM d"), Lang.Culture);

    /// Where the day is from today: "오늘", "내일", "3일 뒤", "2일 전".
    private static string DayFrom(DateTime d) => (d - DateTime.Today).Days switch
    {
        0 => Tr("오늘", "Today"),
        1 => Tr("내일", "Tomorrow"),
        < 0 and var n => Tr($"{-n}일 전", $"{-n}d ago"),
        var n => Tr($"{n}일 뒤", $"In {n}d"),
    };
}
