using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// A paused timer or the one that ends first, the lengths to start with a press, then what else waits.
internal sealed partial class Engine
{
    private static readonly int[] QuickMinutes = [5, 10, 25, 60];

    private List<Section> TimersBoard()
    {
        bool small = host.Window.StageSmall;
        var waiting = Timers.WithPaused.ToList();
        var first = waiting.Find(e => e.Kind == "timer");
        var sections = new List<Section>();
        if (first is not null)
        {
            var stage = TimerItem(first);
            stage.Data = (Func<ResultItem, Row>)(item => TimerCards.Stage(item, first, PauseTimer(first), () => CancelTimer(first), small, host.Window.SelectRow));
            string title = first.PausedLeft is null ? Tr("진행 중", "In progress") : stage.Subtitle!;
            sections.Add(new Section(title) { Place = small ? TimerPlace.Bare() : TimerPlace.Under(title, small, first: true), Items = { stage } });
            waiting.Remove(first);
        }
        sections.Add(QuickTimers(first is null, small));
        if (waiting.Count > 0)
        {
            string title = Tr("예정", "Coming up");
            var soon = new Section(title, Tr($"{waiting.Count}개", $"{waiting.Count}")) { Place = TimerPlace.Under(title, small, count: waiting.Count, rows: TimerRow.Sheet) };
            bool calendar = Features.On("calendar");
            foreach (var e in waiting)
            {
                var item = SoonItem(e, twoLines: false);
                Action? day = calendar && e.PausedLeft is null ? () => host.Window.OpenCalendar(e.DueAt.Date) : null; // a paused one has no day
                item.Data = (Func<ResultItem, Row>)(x => TimerRow.Make(x, small, day));
                soon.Items.Add(item);
            }
            sections.Add(soon);
        }
        else if (first is null) sections.Add(TypedSamples(TimerSamples, title => TimerPlace.Under(title, small, rows: TimerRow.Sheet), row: x => TimerRow.Make(x, small)));
        return sections;
    }

    private static string[] TimerSamples => Lang.En ? ["10m", "friday 3pm meeting", "tomorrow 9am upload"] : ["10분", "금요일 3시 회의", "내일 9시 업로드"];

    /// One duration and one clock time fit the narrow search field. The board keeps all three examples.
    internal static string TimerExample => string.Join(", ", TimerSamples, 0, 2);

    /// `leads`: no timer runs over them.
    private Section QuickTimers(bool leads, bool small)
    {
        string title = Tr("바로 시작", "Quick Start");
        var quick = new Section(title) { Cells = true, Place = TimerPlace.Under(title, small, first: leads, rows: TimerPlace.Cards(QuickMinutes.Length, TimerCards.QuickGap)) };
        for (int i = 0; i < QuickMinutes.Length; i++)
        {
            var length = TimeSpan.FromMinutes(QuickMinutes[i]);
            var item = QuickItem(i, length);
            item.Data = (Func<ResultItem, Row>)(x => TimerCards.Quick(x, length, leads, small));
            quick.Items.Add(item);
        }
        return quick;
    }

    private ResultItem QuickItem(int at, TimeSpan length)
    {
        var item = StartTimerItem(new TimerAsk("timer", length, Timers.After(length), Tr($"{Timers.DurationText(length)} 타이머", $"{Timers.DurationText(length)} timer")), true);
        item.Id = "timer:quick" + at;
        return item;
    }

    /// 적어서 추가: lines as one would type them and what each would make, read by the parser that reads the typed ones
    /// (Korean and English, so the other languages show the English lines). A press puts the line in the search line,
    /// where Enter starts it. `picked`: the calendar's chosen day. `row`: draws one; null: as a result of two lines.
    private Section TypedSamples(string[] lines, Func<string, Func<System.Windows.Controls.Panel, System.Windows.Controls.Panel>> place, bool plus = false, DateTime? picked = null, Func<ResultItem, Row>? row = null)
    {
        string title = Tr("입력해서 추가", "Type to add");
        var samples = new Section(title) { Place = place(title) };
        foreach (string line in lines)
        {
            if (TimeParse.Read(line, timerField: true, picked) is not { Passed: false } ask) continue;
            string kind = ask.Kind == "timer" ? Tr("타이머", "Timer") : Tr("알림", "Reminder");
            var own = row ?? Row.TwoLines;
            samples.Items.Add(new ResultItem
            {
                Id = "timer:sample:" + line,
                Kind = ItemKind.Command,
                Title = line,
                Subtitle = kind,
                Live = () => ask.Length is not null ? TimerWords.Ends(ask.StartDue) : TimerWords.When(ask.Due),
                Icon = IconSpec.Of(plus ? G.Add : TimerGlyph(ask.Kind)),
                PrimaryLabel = Tr("검색창에 입력", "Put in search"),
                StayOpen = true,
                Run = () => host.Window.Write(line),
                Data = own,
            });
        }
        return samples;
    }

    /// A timer or reminder among those that wait: when it comes, and at the end how far off that is.
    private ResultItem SoonItem(TimerEntry e, bool twoLines = true)
    {
        var item = TimerItem(e);
        if (e.PausedLeft is null && e.Repeat is null) item.Subtitle = TimerWords.When(e.DueAt);
        item.Icon = IconSpec.Of(TimerGlyph(e.Kind));
        if (e.Kind != "timer") item.Live = () => TimerWords.Away(e.Left);
        if (twoLines) item.Data = (Func<ResultItem, Row>)Row.TwoLines;
        return item;
    }

    private static char TimerGlyph(string kind) => kind == "timer" ? G.Stopwatch : G.Bell;
}
