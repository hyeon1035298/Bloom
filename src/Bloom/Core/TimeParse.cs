using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bloom.Core;

/// What a line of text asks for: a timer of some length, or a reminder at some moment with its words.
internal sealed record TimerAsk(string Kind, TimeSpan? Length, DateTime Due, string Label)
{
    /// The day it names is over, or its time on that day: nothing to start.
    public bool Passed { get; init; }
    public ReminderRepeat? Repeat { get; init; }

    // A length counts from pressing Enter, not from when the line was typed.
    public DateTime StartDue => Length is { } span ? Timers.After(span) : Due;
}

/// Reads "10분 타이머", "타이머 1시간 30분", "timer 5m", "30분 뒤 빨래 확인", "15:30 회의 알림", "오후 3시 반에 전화 알려줘",
/// "금요일 3시 회의 알림", "next monday at 9am report" (the days: DayWords, the times: ClockWords). A bare time with no
/// timer / reminder word ("10분") is not taken (it may be a search), except in a field that only starts timers
/// (`timerField`): there "10분 회의" is a 10-minute timer called 회의 and "금요일 3시 회의" a reminder.
internal static partial class TimeParse
{
    [GeneratedRegex(@"(에|\bat)\s", RegexOptions.IgnoreCase)]
    private static partial Regex AtWord();

    [GeneratedRegex(@"^\s*(에|at|to)\s+|\s+(에|at)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex EdgeWords();

    [GeneratedRegex(@"\(\s*\)|\[\s*\]")]
    private static partial Regex EmptyBrackets();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<![\d.:-])([0-9]+(?:\.[0-9]+)?)\s*(시간|hours?|hrs?|h|분|minutes?|mins?|m|초|seconds?|secs?|s)(?=뒤|후|타이머|알림|[^a-z가-힣]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex DurationPart();

    [GeneratedRegex(@"(타이머|timer|스톱워치)", RegexOptions.IgnoreCase)]
    private static partial Regex TimerWord();

    [GeneratedRegex(@"(알림|알려\s*줘|알려줘|리마인더|리마인드|remind(?:er)?(?:\s+me)?)", RegexOptions.IgnoreCase)]
    private static partial Regex ReminderWord();

    /// The reminder words standing for themselves ("알림장" and "알림톡" are other things): what a day with no time needs.
    [GeneratedRegex(@"(?:알림|알려\s*줘|리마인더|리마인드|\bremind(?:er)?)(?![가-힣a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex AsksToRemind();

    [GeneratedRegex(@"(?:(?<![가-힣a-z])|(?<=[분초간]))(뒤에|뒤|후에|후|있다가|in|after)(?![가-힣a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex AfterWord();

    /// A line with no digits can ask for a day or a repeat. One look before any of the patterns run.
    private static readonly SearchValues<string> ReminderStems = SearchValues.Create(
        ["알림", "알려", "리마인", "remind", "매일", "매주", "매월", "매달", "평일", "daily", "every", "weekdays", "weekly", "monthly"], StringComparison.OrdinalIgnoreCase);

    /// `picked`: the day chosen in the calendar, which a time that names no day is on. `now`: the moment it is read at.
    public static TimerAsk? Read(string text, bool timerField = false, DateTime? picked = null, DateTime? now = null)
    {
        string t = text.Trim();
        if (t.Length < 2) return null;
        if (!timerField && !QuickReject.HasDigit(t) && !QuickReject.HasAny(t, ReminderStems)) return null;
        if (RepeatWord().Match(t) is { Success: true } repeat)
            return Repeating(t, repeat, timerField, picked, now ?? DateTime.Now);
        bool timerWord = TimerWord().IsMatch(t), reminderWord = ReminderWord().IsMatch(t), atWord = AtWord().IsMatch(t);
        if (!timerField && !timerWord && !reminderWord && !atWord && !AfterWord().IsMatch(t)) return null; // a search

        var moment = now ?? DateTime.Now;
        var days = DayWords.In(t, moment);
        string line = Without(t, days, d => (d.Index, d.Length)); // no part of a day is a time or a length
        var clock = ClockWords.In(line, asked: timerField || reminderWord);
        var day = DayOf(t, days, clock);

        // a length: "1시간 30분", "90초", "5m". In "오후 3시 30분" the minutes belong to the clock, unlike "3시간 30분".
        var lengths = DurationPart().Matches(line).Where(m => clock is not { } c || !c.Holds(m.Index)).ToList();
        if (Sum(lengths) is not { } length) return null; // past TimeSpan's range, far over the 7-day limit below
        if (length > TimeSpan.Zero)
        {
            // beside a day or a time it says how long the thing takes ("금요일 3시 2시간 회의"), unless it counts from now
            bool afterWord = AfterWord().IsMatch(line);
            bool fromNow = timerWord || clock is null && (day is null || day is { Part: "", Weekly: false } today && today.Date == moment.Date)
                || afterWord && BesideDuration(t, line, lengths);
            if (fromNow)
            {
                if (length > TimeSpan.FromDays(7) || !timerField && !timerWord && !reminderWord && !afterWord) return null;
                string about = Words(AfterWord().Replace(Without(t, lengths, m => (m.Index, m.Length)), " "));
                bool reminder = reminderWord || (afterWord && about.Length > 0 && !timerWord);
                return new TimerAsk(reminder ? "reminder" : "timer", length, Timers.After(length),
                    about.Length > 0 ? about : reminder ? Tr("알림", "Reminder") : Tr($"{Timers.DurationText(length)} 타이머", $"{Timers.DurationText(length)} timer"));
            }
        }

        if (clock is null)
        {
            // a day alone is at its usual time, but not when the line has a time that could not be read
            if (day is null || ClockWords.Tried(line) || !timerField && !AsksToRemind().IsMatch(t)) return null;
        }
        else if (!timerField && !timerWord && !reminderWord && !atWord) return null;
        if (Due(moment, day, clock, picked) is not var (due, passed)) return null;

        string rest = clock is { } said ? Without(t, said.Index, said.Length) : t;
        if (day is { } named)
        {
            // "금요일 저녁 약속": a meal is what it is about, unless it says which seven is meant ("금요일 저녁 7시")
            bool meal = named.Part is "아침" or "점심" or "저녁" && !(clock is { } c && Together(t, named.Index, named.Length, c.Index, c.Length));
            rest = Without(rest, named.Index, meal ? named.Bare : named.Length);
        }
        rest = Words(rest);
        // in the search line "금요일 알림" asks for nothing, and "오늘 온 알림" has no time that could be over
        if (clock is null && !timerField && (rest.Length == 0 || passed)) return null;
        return new TimerAsk("reminder", null, due, rest.Length > 0 ? rest : Tr("알림", "Reminder")) { Passed = passed };
    }

    /// When it is due: on the line's day, else on the picked one, else today or tomorrow, whichever is ahead. `passed`: a
    /// day was named or picked and the time on it is over. Null for a day or a time that does not exist.
    private static (DateTime due, bool passed)? Due(DateTime now, NamedDay? day, NamedTime? clock, DateTime? picked)
    {
        if (day is { Date: null }) return null;
        var on = day?.Date ?? (picked?.Date is { } p && p != now.Date ? p : null);
        if (on is { Year: 9999 }) return null; // the night after its last day is past what a date holds
        string part = day?.Part ?? "";
        bool today = (on ?? now.Date) == now.Date, weekly = day is { Weekly: true };
        TimeSpan time;
        if (clock is not { } c) time = ClockWords.Usual(part);
        else if (ClockWords.IntoDay(c, part, on is not null) is { } into) time = into;
        else return null;

        var start = on ?? now.Date;
        if (time > DateTime.MaxValue - start) return null; // midnight can be on the following day
        var due = start + time;
        if (due <= now)
        {
            // "9시" in the evening is nine tonight; with that over too, a weekday is the next week's and a time tomorrow's
            if (weekly) due = due.AddDays(7);
            else if (today && time.TotalHours < 12 && clock is { } either && ClockWords.EitherHalf(either, part, on is not null) && due.AddHours(12) > now) due = due.AddHours(12);
            else if (on is null) due = due.AddDays(1);
        }
        else if (today && !weekly && time.TotalDays >= 1 && due.AddDays(-1) > now) due = due.AddDays(-1); // "밤 1시" said at half past midnight
        due = due.ToUniversalTime().ToLocalTime(); // a clock time in the spring gap: show when it will actually ring
        return (due, on is not null && due <= now);
    }

    /// The day the line means: the one beside the time, else the first.
    private static NamedDay? DayOf(string t, List<NamedDay> days, NamedTime? clock)
    {
        NamedDay? first = null;
        foreach (var d in days)
        {
            if (clock is { } c && Together(t, d.Index, d.Length, c.Index, c.Length)) return d;
            if (first is null && !d.BesideTimeOnly && !(d.WithTimeOnly && clock is null)) first = d;
        }
        return first;
    }

    private static TimeSpan? Sum(List<Match> lengths)
    {
        var sum = TimeSpan.Zero;
        try
        {
            foreach (var m in lengths)
            {
                double n = double.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                sum += char.ToLowerInvariant(m.Groups[2].Value[0]) switch
                {
                    '시' or 'h' => TimeSpan.FromHours(n),
                    '분' or 'm' => TimeSpan.FromMinutes(n),
                    _ => TimeSpan.FromSeconds(n),
                };
            }
        }
        catch (OverflowException)
        {
            return null;
        }
        return sum;
    }

    /// Only the nearest duration on either side can be next to "after": another duration has digits in the way.
    private static bool BesideDuration(string text, string line, List<Match> lengths)
    {
        int next = 0;
        foreach (Match word in AfterWord().Matches(line))
        {
            while (next < lengths.Count && lengths[next].Index < word.Index) next++;
            bool Beside(Match part) => Together(text, word.Index, word.Length, part.Index, part.Length);
            if (next > 0 && Beside(lengths[next - 1]) || next < lengths.Count && Beside(lengths[next])) return true;
        }
        return false;
    }

    /// Two spans with nothing but spaces and marks between them.
    private static bool Together(string t, int a, int aLength, int b, int bLength)
    {
        int from = Math.Min(a + aLength, b + bLength), to = Math.Max(a, b);
        return to <= from || t.AsSpan(from, to - from).Trim(" ,-()").IsEmpty;
    }

    /// The line with a span of it blank, so that every other word keeps its place.
    private static string Without(string t, int index, int length) => string.Concat(t.AsSpan(0, index), new string(' ', length), t.AsSpan(index + length));

    /// Blank all the spans on a single copy, even when a paste names many days or durations.
    private static string Without<T>(string text, List<T> parts, Func<T, (int Index, int Length)> range) =>
        parts.Count == 0 ? text : string.Create(text.Length, (text, parts, range), static (line, source) =>
        {
            source.text.AsSpan().CopyTo(line);
            foreach (var part in source.parts)
            {
                var (index, length) = source.range(part);
                line.Slice(index, length).Fill(' ');
            }
        });

    /// What is left once the time is out of the line: the words the reminder says.
    private static string Words(string rest)
    {
        rest = TimerWord().Replace(rest, " ");
        rest = ReminderWord().Replace(rest, " ");
        rest = EmptyBrackets().Replace(rest, " ");
        rest = Spaces().Replace(rest, " ");
        rest = EdgeWords().Replace(rest, " ").Trim(' ', ',', '.', '·', ':');
        return rest is "에" or "at" ? "" : rest;
    }
}
