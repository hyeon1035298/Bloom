using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Bloom.Core;

internal static partial class TimeParse
{
    [GeneratedRegex(@"(?<!\w)(?:" +
        @"(?<daily>매일|daily|every\s*day)" +
        @"|(?<weekdays>평일(?:마다)?|every\s+weekdays?|weekdays)" +
        @"|(?:매주\s*|every\s+|weekly\s+(?:on\s+)?)(?:" + DayWords.RepeatWeekday + @")" +
        @"|(?:매월|매달)\s*(?<dom>[0-9]+)\s*일" +
        @"|(?:every\s+month|monthly)\s+(?:on\s+)?(?:the\s+)?(?<dom>[0-9]+)(?![0-9])(?:st|[nr]d|th)?" +
        @")(?:에는|에)?(?![가-힣a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex RepeatWord();

    /// The short clock spellings of the schedule field, including "9:5" and "9시 5".
    [GeneratedRegex(@"^(?:at\s*)?([0-9]{1,2})\s*[:시]\s*([0-9]{1,2})?\s*분?$", RegexOptions.IgnoreCase)]
    private static partial Regex ShortClock();

    /// A command's schedule has no label, and a clock alone means daily. Its unqualified hours are 24-hour times.
    internal static TimeSpan? DailyTime(string text)
    {
        var m = RepeatWord().Match(text);
        if (m.Success && (!m.Groups["daily"].Success || m.Index != 0)) return null;
        string line = text[m.Length..].Trim();
        if (RepeatClock(line) is not { Index: 0 } clock || clock.Length != line.Length) return null;
        return ClockWords.IntoDay(clock, "", false) is { TotalDays: < 1 } at ? at : null;
    }

    private static NamedTime? RepeatClock(string line)
    {
        if (ShortClock().Match(line) is not { Success: true } m) return ClockWords.In(line, asked: true);
        var h = m.Groups[1];
        int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        return new NamedTime(0, line.Length, int.Parse(h.Value, CultureInfo.InvariantCulture), min, "") { LeadingZero = h.Value.StartsWith('0') };
    }

    /// A repeat names the day, so "매일 9시" always means the same nine, even when typed at ten.
    private static TimerAsk? Repeating(string text, Match m, bool field, DateTime? picked, DateTime now)
    {
        string kind;
        int day = 0;
        if (m.Groups["wd"].Success)
        {
            kind = "weekly";
            day = (DayWords.Weekday(m.Groups["wd"].Value.ToLowerInvariant()) + 1) % 7;
        }
        else if (m.Groups["dom"].Success)
        {
            kind = "monthly";
            if (m.Groups["dom"].Length > 2 || !int.TryParse(m.Groups["dom"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out day)) return null;
        }
        else kind = m.Groups["daily"].Success ? "daily" : "weekdays";

        string line = Without(text, m.Index, m.Length).Trim();
        if (RepeatWord().IsMatch(line)) return null;
        TimeSpan time;
        if (RepeatClock(line) is { } clock)
        {
            if (ClockWords.IntoDay(clock, "", true) is not { } at) return null;
            time = at;
            line = Without(line, clock.Index, clock.Length);
        }
        else
        {
            // A numbered day stands on its own. "daily news" and "평일 영업시간" are still searches.
            if (ClockWords.Tried(line) || DurationPart().IsMatch(line) ||
                !field && kind != "monthly" && !AsksToRemind().IsMatch(text)) return null;
            time = ClockWords.Usual("");
        }
        var repeat = new ReminderRepeat(kind, day, (int)time.TotalMinutes);
        var start = picked is { } on && on.Date > now.Date ? on.Date.AddTicks(-1) : now;
        if (repeat.Next(start) is not { } next) return null;
        string label = Words(line);
        return new TimerAsk("reminder", null, next.LocalDateTime, label.Length > 0 ? label : Tr("알림", "Reminder")) { Repeat = repeat };
    }
}
