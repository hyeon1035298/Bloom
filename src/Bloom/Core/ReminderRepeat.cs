using System;

namespace Bloom.Core;

/// A local calendar rule, independent of the instant of the next alarm. Day is a DayOfWeek for weekly
/// reminders and a day of the month for monthly ones. The early hours of a named night belong to that night.
internal sealed record ReminderRepeat(string Kind, int Day, int Minute)
{
    internal bool Valid => Minute is >= 0 and < 29 * 60 && Kind switch
    {
        "daily" or "weekdays" => Day == 0,
        "weekly" => Day is >= 0 and <= 6,
        "monthly" => Day is >= 1 and <= 31,
        _ => false,
    };

    /// Start with the local day of the wake, not the day the PC went to sleep. Resolve each wall time afresh:
    /// a skipped hour rings after the jump, a repeated hour once at its standard offset. Compare instants, since
    /// the wall clock can go backwards or be past a skipped time whose alarm has not yet rung.
    internal DateTimeOffset? Next(DateTimeOffset after, TimeZoneInfo? zone = null)
    {
        if (!Valid) return null;
        zone ??= TimeZoneInfo.Local;
        var date = TimeZoneInfo.ConvertTime(after, zone).Date;
        if (Minute >= 24 * 60 && date > DateTime.MinValue) date = date.AddDays(-1);
        try
        {
            while (true)
            {
                var on = Kind switch
                {
                    "weekly" => date.AddDays((Day - (int)date.DayOfWeek + 7) % 7),
                    "weekdays" when date.DayOfWeek == DayOfWeek.Saturday => date.AddDays(2),
                    "weekdays" when date.DayOfWeek == DayOfWeek.Sunday => date.AddDays(1),
                    "monthly" => DayWords.NextMonthDay(date, Day),
                    _ => date,
                };
                var wall = on.AddMinutes(Minute);
                var at = new DateTimeOffset(wall, zone.GetUtcOffset(wall));
                if (at > after) return TimeZoneInfo.ConvertTime(at, zone);
                date = on.AddDays(1);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return null; // past the last date the calendar can hold
        }
    }
}
