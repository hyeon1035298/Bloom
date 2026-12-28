using System;

namespace Bloom.Core;

/// Short times in lists. An age counts completed minutes, a deadline rounds the time left, and a notice keeps the
/// exact clock time. Work from a single reading of the clock, even across midnight.
internal static class TimeWords
{
    /// A tool uses the clock after an hour, a result uses hours and days.
    public static string Ago(DateTime at, DateTime now, bool clock = false)
    {
        var d = now - at;
        if (d.TotalMinutes < 1) return Tr("방금", "Just now");
        if (d.TotalMinutes < 60) return Tr($"{(int)d.TotalMinutes}분 전", $"{(int)d.TotalMinutes}m ago");
        if (clock) return at.ToString(at.Date == now.Date ? Tr("tt h:mm", "h:mm tt") : Tr("M월 d일", "MMM d"), Lang.Culture);
        if (at.Date == now.Date) return Tr($"{(int)d.TotalHours}시간 전", $"{(int)d.TotalHours}h ago");
        if (at.Date == now.Date.AddDays(-1)) return Tr("어제", "Yesterday");
        if (d.TotalDays < 7) return Tr($"{(int)Math.Ceiling(d.TotalDays)}일 전", $"{(int)Math.Ceiling(d.TotalDays)}d ago");
        return Day(at, now.Date);
    }

    public static string Day(DateTime t, DateTime today) =>
        t.Date == today ? Tr("오늘", "Today")
        : t.Date == today.AddDays(-1) ? Tr("어제", "Yesterday")
        : t.ToString(t.Year == today.Year ? Tr("M월 d일", "MMM d") : Tr("yyyy. M. d.", "MMM d, yyyy"), Lang.Culture);

    public static string Clock(DateTime t) => $"{t:HH:mm}";

    /// "14:05" today, "11월 6일 14:05" on another day.
    public static string At(DateTime t) => t.Date == DateTime.Today ? Clock(t) : Tr($"{t.Month}월 {t.Day}일 {t:HH:mm}", $"{t.Month}/{t.Day} {t:HH:mm}");

    /// "오늘 12:50", "내일 09:00", within a week "목요일 15:00", later "1월 9일 (토) 18:00".
    public static string Reminder(DateTime d)
    {
        var today = DateTime.Today;
        int days = (d.Date - today).Days;
        return days is > 1 and < 7 ? $"{d.ToString("dddd", Lang.Culture)} {Clock(d)}" : Timers.WhenText(d, today);
    }

    /// How far off a reminder or a limit's reset is, in its largest unit: "39분 뒤", "21시간 뒤", "2일 뒤".
    public static string Away(TimeSpan left)
    {
        if (left.TotalMinutes < 1) return Tr("곧", "Soon");
        if (left.TotalMinutes < 59.5) return Tr($"{Math.Round(left.TotalMinutes)}분 뒤", $"In {Math.Round(left.TotalMinutes)} min");
        if (left.TotalHours < 23.5) return Tr($"{Math.Round(left.TotalHours)}시간 뒤", $"In {Math.Round(left.TotalHours)} hr");
        return Tr($"{Math.Round(left.TotalDays)}일 뒤", $"In {Math.Round(left.TotalDays)}d");
    }
}
