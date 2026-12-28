using System;

namespace Bloom.Core;

/// How the home, the timer view and the calendar say when something ends or comes, and how much of a timer is left.
internal static class TimerWords
{
    /// "12:27에 끝남", "내일 00:12에 끝남".
    public static string Ends(DateTime due)
    {
        string when = due.Date == DateTime.Today ? Clock(due) : Timers.WhenText(due);
        return Tr($"{when}에 끝남", $"Ends at {when}");
    }

    public static string Clock(DateTime d) => TimeWords.Clock(d);

    public static string StopRepeat => Tr("반복 끄기", "Stop repeating");

    /// The rule as entered, even when just this occurrence has moved.
    public static string Schedule(ReminderRepeat repeat)
    {
        int hour = repeat.Minute / 60, minute = repeat.Minute % 60;
        int nightHour = hour == 24 ? 12 : hour - 24;
        string clock = repeat.Minute > 24 * 60
            ? Tr($"밤 {nightHour}:{minute:00}", $"{nightHour}:{minute:00} AM")
            : $"{hour:00}:{minute:00}";
        return repeat.Kind switch
        {
            "weekdays" => Tr($"평일 {clock}", $"Weekdays at {clock}"),
            "weekly" => Tr($"매주 {Weekday()} {clock}", $"Every {Weekday()} at {clock}"),
            "monthly" => Tr($"매월 {repeat.Day}일 {clock}", $"Monthly on day {repeat.Day} at {clock}"),
            _ => Tr($"매일 {clock}", $"Daily at {clock}"),
        };

        string Weekday() => Lang.Culture.DateTimeFormat.GetDayName((DayOfWeek)repeat.Day);
    }

    /// In the narrow tool list the countdown already says how far off the reminder is.
    public static string Brief(TimerEntry e) => e.Repeat is not { } repeat ? Timers.WhenText(e.DueAt)
        : Moved(repeat, e.DueAt) ? When(e) : Schedule(repeat);

    private static bool Moved(ReminderRepeat repeat, DateTime due) => due.Hour * 60 + due.Minute != repeat.Minute;

    /// Show the actual time too when a snooze, an extension or a change of offset moved this one.
    public static string Next(ReminderRepeat repeat, DateTime due, bool projected = false)
    {
        string date = due.ToString(Tr("M월 d일", "MMM d"), Lang.Culture);
        if (Moved(repeat, due)) date += " " + Clock(due);
        string rule = Schedule(repeat);
        return projected ? $"{rule}, {date}" : Tr($"{rule}, 다음 {date}", $"{rule}, next {date}");
    }

    public static string Started(TimerAsk ask, DateTime due) => ask.Repeat is { } repeat ? Next(repeat, due)
        : ask.Kind == "timer" ? Tr($"타이머 시작, {Timers.WhenText(due)} 종료", $"Timer started, ends at {Timers.WhenText(due)}")
        : Tr($"{Timers.WhenText(due)} 알림 설정됨", $"Reminder set for {Timers.WhenText(due)}");

    public static string Marked(TimerEntry e) => e.Repeat is null ? e.Label : "↻ " + e.Label;

    public static string When(TimerEntry e) => e.Repeat is not { } repeat ? When(e.DueAt) : Next(repeat, e.DueAt, e.Projected);

    public static string When(DateTime d) => TimeWords.Reminder(d);

    public static string Away(TimeSpan left) => TimeWords.Away(left);

    /// A timer's whole length as it stands now (what was added to it counts), to the second.
    public static TimeSpan Length(TimerEntry e) => TimeSpan.FromSeconds(Math.Max(0, Math.Round((e.Due - e.Started) / 1000.0)));

    /// The part of its length still left, 0…1; a timer kept without its start has no length to measure by, and is whole.
    public static double Share(TimerEntry e) => e.Started <= 0 ? 1 : e.Due <= e.Started ? 0 : Math.Clamp(e.Left.TotalMilliseconds / (e.Due - e.Started), 0, 1);
}
