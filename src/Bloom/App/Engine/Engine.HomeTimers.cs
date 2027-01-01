using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal sealed partial class Engine
{
    /// A single short row holds the first countdown; larger cards give two lines to each.
    private Section TimersBlock(List<TimerEntry> waiting, HomeWidget w)
    {
        var block = new Section(Tr("타이머와 알림", "Timers and reminders"))
        {
            WidgetKey = w.LargeTimer == true ? "large" : null,
            Choice = () => Section2.Adder(Tr("추가", "Add"), Tr("타이머와 알림", "Timers and reminders"), () => host.OpenView(Mode.Timers)),
            Size = wide => HomeSpec.Between(1, wide >= DayRows.Split ? 5 : 7, 4).UpTo(6),
        };
        var timers = waiting.Where(e => e.Kind == "timer").Take(4).ToList();
        foreach (var e in timers)
        {
            var item = TimerItem(e);
            if (e.PausedLeft is null) item.Subtitle = TimerWords.Ends(e.DueAt);
            var actions = item.MoreActions!;
            item.MoreActions = () => [.. actions(), new ActionItem
            {
                Title = w.LargeTimer == true ? Tr("기본", "Default") : Tr("큰 숫자", "Large numbers"),
                Glyph = G.Clock, StayOpen = true,
                Run = () =>
                {
                    ChangeBlock(block, saved => saved.LargeTimer = saved.LargeTimer == true ? null : true);
                },
            }];
            block.Items.Add(item);
        }
        foreach (var e in waiting.Where(e => e.Kind != "timer").Take(7)) block.Items.Add(ReminderLine(e));
        block.Lay = at => TimerCard.Lay(block, at, timers, CancelTimer, w.LargeTimer == true);
        return block;
    }

    /// The same line under the countdown as under the seven days. Keep Enter and the actions of the calendar.
    private ResultItem ReminderLine(TimerEntry e)
    {
        var item = SoonItem(e, twoLines: false);
        item.Tip = item.Subtitle;
        item.Subtitle = TimerWords.Clock(e.DueAt) + (e.Repeat is null ? "" : " ↻");
        item.Live = null;
        item.Accessory = (e.DueAt.Date - DateTime.Today).Days switch
        {
            0 or 1 => DayFrom(e.DueAt.Date),
            > 1 and < 7 => e.DueAt.ToString("dddd", Lang.Culture),
            _ => Day(e.DueAt),
        };
        return item;
    }
}
