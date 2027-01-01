using System;

namespace Bloom.Core;

/// 조용한 시간 (설정 > 작업 알림): the hours of a day in which only what waits for an answer shows a card. The start is
/// in and the end is out; an end that is not after the start is on the next day, so the same time twice is a whole day.
internal static class QuietHours
{
    public const int Day = 24 * 60;

    public static bool Now(DateTime at) => Settings.Current is { QuietHours: true } s && Within(s.QuietFrom, s.QuietTo, at);

    /// `from` and `to` in minutes of the day.
    public static bool Within(int from, int to, DateTime at)
    {
        int now = at.Hour * 60 + at.Minute;
        return from < to ? now >= from && now < to : now >= from || now < to;
    }
}
