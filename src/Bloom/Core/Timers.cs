using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Bloom.Core;

/// A running timer ("10분 타이머") or a reminder ("30분 뒤 빨래 확인", "15:30 회의 알림").
internal sealed class TimerEntry : IJsonOnDeserialized
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "timer"; // timer | reminder
    public string Label { get; set; } = "";
    public long Due { get; set; } // unix ms; while paused, only Due - Started matters
    public long Started { get; set; } // unix ms (a timer's bar)
    public long? PausedLeft { get; set; } // remaining milliseconds instead of a deadline
    public ReminderRepeat? Repeat { get; set; }
    internal bool Projected { get; private set; } // a later date in a calendar, not the alarm that can be moved

    void IJsonOnDeserialized.OnDeserialized()
    {
        Json.CheckTime(Due);
        Json.CheckTime(Started);
        if (Kind != "reminder" || Repeat is { Valid: false }) Repeat = null;
        if (PausedLeft is { } left && (Kind != "timer" || left <= 0 || left > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()))
            throw new System.Text.Json.JsonException("invalid paused timer");
    }

    [JsonIgnore] public DateTime DueAt => DateTimeOffset.FromUnixTimeMilliseconds(Due).LocalDateTime;
    [JsonIgnore] public TimeSpan Left => LeftAt(DateTimeOffset.UtcNow);
    internal TimeSpan LeftAt(DateTimeOffset now) => PausedLeft is { } left ? TimeSpan.FromMilliseconds(left) : DateTimeOffset.FromUnixTimeMilliseconds(Due) - now;

    /// The card that rings keeps its own time. Only the next alarm goes back into the store, under the same id.
    internal TimerEntry? Next(DateTimeOffset after, bool projected = false)
    {
        if (Repeat?.Next(after) is not { } at) return null;
        var next = (TimerEntry)MemberwiseClone();
        next.Due = at.ToUnixTimeMilliseconds();
        next.Projected = projected;
        return next;
    }

    /// Jump to the first day in view, without walking (or storing) the dates between now and then.
    internal IEnumerable<TimerEntry> FromDay(DateTime day, int limit, DateTime? before = null)
    {
        var current = DueAt.Date >= day ? this : Next(day.AddTicks(-1), projected: true);
        while (current is not null && (before is null || current.DueAt < before))
        {
            yield return current;
            if (--limit == 0 || Repeat is null) yield break;
            current = current.Next(DateTimeOffset.FromUnixTimeMilliseconds(current.Due), projected: true);
        }
    }
}

/// The timers and reminders that are waiting (timers.json; they survive a restart, and one that came due while
/// Bloom was off rings as soon as it starts).
internal sealed class Timers
{
    public List<TimerEntry> Items { get; set; } = new();

    [JsonIgnore] private static Saver? saver;
    [JsonIgnore] public static Timers Current { get; private set; } = new();
    public static event Action? Changed;

    public static void Load()
    {
        saver?.Dispose();
        Current = Json.Load<Timers>(Paths.In("timers.json"));
        saver = Saver.ForJson(Paths.In("timers.json"), () => Current, delayMs: 0);
        Changed?.Invoke();
    }

    /// The calendar and other lists of deadlines have no date for a paused timer.
    public static IEnumerable<TimerEntry> Waiting => Current.Items.Where(t => t.PausedLeft is null).OrderBy(t => t.Due);

    public static IEnumerable<TimerEntry> WithPaused => Current.Items.Where(t => t.PausedLeft is not null).Concat(Waiting);

    /// Keep the next ticking countdown on stage. Paused timers keep their list order.
    public static TimerEntry? Featured(List<TimerEntry> entries) =>
        entries.Find(t => t.Kind == "timer" && t.PausedLeft is null) ?? entries.Find(t => t.Kind == "timer");

    /// Only a calendar needs more than the next occurrence, and only for the days it shows.
    public static IEnumerable<TimerEntry> Between(IEnumerable<TimerEntry> waiting, DateTime start, DateTime end) =>
        waiting.SelectMany(t => t.FromDay(start, int.MaxValue, end)).OrderBy(t => t.Due);

    /// Only a visible countdown needs the seconds between now and the next alarm. The dispatcher takes
    /// a signed number of milliseconds; a reminder further away gets another look at that boundary.
    internal TimeSpan? NextTick(long now, bool showing, bool timerView)
    {
        if (showing && timerView) return TimeSpan.FromSeconds(1);
        long? first = null;
        foreach (var t in Items)
        {
            if (t.PausedLeft is not null) continue;
            if (showing) return TimeSpan.FromSeconds(1);
            if (first is null || t.Due < first) first = t.Due;
        }
        if (first is not { } due) return null;
        return TimeSpan.FromMilliseconds(due <= now ? 1 : Math.Min(due - now, int.MaxValue));
    }

    /// Lengths are elapsed time, even over a change in the UTC offset. Only the display is local time.
    public static DateTime After(TimeSpan length, DateTimeOffset? start = null) =>
        (start ?? DateTimeOffset.UtcNow).Add(length).LocalDateTime;

    public static TimerEntry Add(string kind, string label, DateTime due, ReminderRepeat? repeat = null)
    {
        var e = new TimerEntry
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            Kind = kind,
            Label = label,
            Due = new DateTimeOffset(due).ToUnixTimeMilliseconds(),
            Started = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Repeat = repeat,
        };
        Current.Items.Add(e);
        Touch();
        return e;
    }

    /// → the way back; one that came due meanwhile rings as it comes back.
    public static Action? Remove(string id) => ListUndo.Take(() => Current.Items, t => t.Id == id, Touch);

    /// 설정 > 데이터 > 타이머 · 알림: every waiting timer and reminder is cancelled (none rings) → how many went.
    public static int Clear()
    {
        int n = Current.Items.Count;
        if (n == 0) return 0;
        Current.Items.Clear();
        Touch();
        return n;
    }

    /// Shift both ends by the time spent paused, so the ruler resumes at the same mark.
    public static void SetPaused(string id, bool paused)
    {
        if (Current.Items.Find(t => t.Id == id) is not { Kind: "timer" } e || paused == e.PausedLeft.HasValue) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (e.PausedLeft is { } left)
        {
            long due = Math.Min(now + left, DateTimeOffset.MaxValue.ToUnixTimeMilliseconds());
            if (e.Started > 0) e.Started = Math.Max(0, due - (e.Due - e.Started));
            e.Due = due;
            e.PausedLeft = null;
        }
        else
        {
            if (e.Due <= now) return;
            e.PausedLeft = e.Due - now;
        }
        Touch();
    }

    public static void Extend(string id, TimeSpan by)
    {
        if (Current.Items.Find(t => t.Id == id) is { } e) MoveDue(e, by);
    }

    /// An open menu can outlive the occurrence it was made for. Its successor has the same id.
    public static void Extend(TimerEntry entry, TimeSpan by)
    {
        if (Current.Items.Contains(entry)) MoveDue(entry, by);
    }

    private static void MoveDue(TimerEntry e, TimeSpan by)
    {
        long due = Math.Clamp(e.Due + (long)by.TotalMilliseconds, DateTimeOffset.MinValue.ToUnixTimeMilliseconds(), DateTimeOffset.MaxValue.ToUnixTimeMilliseconds());
        if (e.PausedLeft is { } left) e.PausedLeft = Math.Max(1, left + (due - e.Due));
        e.Due = due;
        Touch();
    }

    /// Snooze just this occurrence. If the next regular alarm is even closer, leave it in place as well.
    public static void Snooze(TimerEntry fired, DateTimeOffset? at = null)
    {
        var until = (at ?? DateTimeOffset.UtcNow).AddMinutes(5);
        if (fired.Repeat is not null && Current.Items.Find(t => t.Id == fired.Id) is { } next && next.Due >= until.ToUnixTimeMilliseconds())
        {
            next.Due = until.ToUnixTimeMilliseconds();
            Touch();
        }
        else Add(fired.Kind, fired.Label, until.LocalDateTime);
    }

    /// One card per due entry, however many times it would have rung while the PC was asleep.
    public static List<TimerEntry> TakeDue(DateTimeOffset? at = null)
    {
        var moment = at ?? DateTimeOffset.UtcNow;
        long now = moment.ToUnixTimeMilliseconds();
        bool Ready(TimerEntry t) => t.PausedLeft is null && t.Due <= now;
        var due = Current.Items.Where(Ready).ToList();
        if (due.Count > 0)
        {
            Current.Items.RemoveAll(Ready);
            foreach (var e in due)
                if (e.Next(moment) is { } next) Current.Items.Add(next);
            Touch();
        }
        return due;
    }

    private static void Touch()
    {
        saver?.Touch();
        Changed?.Invoke();
    }

    public static void Flush() => saver?.Flush();

    /// "9:41" / "1:02:05" / "3일 4시간" — what is left, for the lists.
    public static string LeftText(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalDays >= 1) return Tr($"{(int)t.TotalDays}일 {t.Hours}시간", $"{(int)t.TotalDays}d {t.Hours}h");
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// "10분", "1시간 30분", "90초"
    public static string DurationText(TimeSpan t)
    {
        var parts = new List<string>();
        if (t.Hours + t.Days * 24 > 0) parts.Add(Tr($"{t.Hours + t.Days * 24}시간", $"{t.Hours + t.Days * 24} hr"));
        if (t.Minutes > 0) parts.Add(Tr($"{t.Minutes}분", $"{t.Minutes} min"));
        if (t.Seconds > 0 && t.TotalMinutes < 10) parts.Add(Tr($"{t.Seconds}초", $"{t.Seconds}s"));
        return parts.Count == 0 ? Tr("0초", "0s") : string.Join(" ", parts);
    }

    /// A date with no year is taken for the nearest one, which is at most this many days off.
    private const int NearestDays = 183;

    /// "오늘 15:30" / "내일 09:00" / "10월 9일 (금) 18:00"; with the year for a day of another one that is not the nearest of
    /// its date. The weekday lets a reminder be checked against the words it was read from.
    public static string WhenText(DateTime d, DateTime? now = null)
    {
        var today = (now ?? DateTime.Now).Date;
        string day = (d.Date - today).Days switch
        {
            0 => Tr("오늘", "Today"),
            1 => Tr("내일", "Tomorrow"),
            var days => d.ToString(d.Year == today.Year || days is >= -NearestDays and <= NearestDays ? Tr("M월 d일 (ddd)", "MMM d (ddd)") : Tr("yyyy년 M월 d일 (ddd)", "MMM d, yyyy (ddd)"), Lang.Culture),
        };
        return $"{day} {d:HH:mm}";
    }
}
