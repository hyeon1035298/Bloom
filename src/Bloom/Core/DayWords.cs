using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bloom.Core;

/// The days people write: "내일", "금요일", "다음 주 화요일", "3일 뒤", "12월 30일", "next friday", "Dec 30". The one place that
/// reads them, for the reminders (TimeParse) and for the day counting in the search line (DateCalc).
internal static partial class DayWords
{
    private const string Month = @"(?<mn>(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]{0,6})";

    /// 2026-12-25 · 2026.12.25 · 2026/12/25 · 12/25 · 2026년 12월 25일 · 12월 25일 · Dec 25 (2026) · 25 Dec
    private const string Dated =
        @"(?:(?<y>\d{4})\s*[-./]\s*(?<m>\d{1,2})\s*[-./]\s*(?<d>\d{1,2})\.?" +
        @"|(?:(?<y>\d{4})\s*년\s*)?(?<m>\d{1,2})\s*월\s*(?<d>\d{1,2})\s*일" +
        @"|(?<m>\d{1,2})\s*/\s*(?<d>\d{1,2})" +
        @"|" + Month + @"\.?\s+(?<d>\d{1,2})(?:st|nd|rd|th)?(?:,?\s*(?<y>\d{4}))?" +
        @"|(?<d>\d{1,2})(?:st|nd|rd|th)?\s+" + Month + @"\.?(?:,?\s*(?<y>\d{4}))?)";

    private const string Holidays =
        @"크리스마스|성탄절|christmas|새해|신정|new\s*year'?s?(?:\s*day)?|발렌타인\s*데이|밸런타인\s*데이|valentine'?s?(?:\s*day)?|화이트\s*데이|white\s*day|할로윈|halloween|빼빼로\s*데이|어린이날|삼일절|현충일|제헌절|광복절|개천절|한글날";

    /// A date or a word for one, as DateCalc's questions take it. ReadDate reads what it matched.
    public const string DatePattern = "(?:" + Dated + "|(?<word>오늘|today|내일|tomorrow|모레|어제|yesterday|" + Holidays + "))";

    private const string WeekdayKo = @"(?<wd>[월화수목금토일])(?:요일|욜)";
    private const string WeekdayEn = @"(?<wd>mon|tues|wednes|thurs|fri|satur|sun)day";
    private const string WeekdayShort = @"mon|tues?|wed|thu(?:rs?)?|fri|sat|sun";
    internal const string RepeatWeekday = WeekdayKo + "|" + WeekdayEn + "|(?<wd>" + WeekdayShort + ")";

    /// A weekday written beside a date, which decides nothing.
    private const string AnyWeekday = @"(?:[월화수목금토일](?:요일|욜)|(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?(?![a-z]))";

    [GeneratedRegex(
        @"(?<![\w.:/-])(?:(?:on|by)\s+)?(?:" +
        // 12월 30일(수) · Tue, Jan 5 · 1/5/2027 · 내년 3월 2일; not the start of a time ("dec 3pm") or of a longer number
        @"(?<nextyear>내년\s*)?(?:" + AnyWeekday + @"\s*,?\s*)?(?<date>(?<m>\d{1,2})/(?<d>\d{1,2})/(?<y>\d{4})|" + Dated + @")(?![\dT:/]|\s*(?:am|pm)\b)(?:\s*\(\s*(?:[월화수목금토일]|" + AnyWeekday + @")\s*\)|,?\s*" + AnyWeekday + @")?" +
        @"|(?<holiday>(?<word>" + Holidays + @"))" +
        // 3일 뒤 · 두 달 뒤 · 이틀 뒤 · in 3 days · a week from now
        @"|(?:(?<n>\d{1,4})\s*(?<u>일|주일?|개월|달|년)|(?<n>한|두|세)\s*(?<u>주일?|달)|(?<count>하루|이틀|사흘|나흘|닷새|엿새|일주일|열흘|보름))\s*(?:뒤|후)" +
        @"|(?:in|after)\s+(?<n>\d{1,4}|an?|one|two|three)\s+(?<u>days?|weeks?|months?|years?)" +
        @"|(?<n>\d{1,4}|an?|one|two|three)\s+(?<u>days?|weeks?|months?|years?)\s+(?:later|from\s+(?:now|today))" +
        // 이번 주 금요일 · 다음 주말 · 다음 주 · next week on friday · friday next week
        @"|(?<week>지난|저번|이번|금|다다음|다음|담|차)\s*주\s*" + WeekdayKo +
        @"|(?<week>지난|저번|이번|다다음|다음|담)\s*주(?<wd>말)" +
        @"|(?<week>다다음|다음|담)\s*주" +
        @"|(?<week>last|this|next)\s+week\s+(?:on\s+)?" + WeekdayEn +
        @"|(?<week>last|this|next)\s+week(?<wd>end)" +
        @"|(?<week>next)\s+week" +
        @"|" + WeekdayEn + @"\s+(?:of\s+)?(?<week>last|this|next)\s+week" +
        // 금요일 · 오는 금요일 · next friday · fri
        @"|(?:(?<which>지난|저번|이번|다음|돌아오는|오는)\s*)?" + WeekdayKo +
        @"|(?:(?<which>last|this|next)\s+)?" + WeekdayEn +
        @"|(?<which>last|this|next)\s+(?<wd>" + WeekdayShort + @")" +
        @"|(?<short>" + WeekdayShort + @")" +
        @"|(?<near>오늘|금일|(?:내일|낼)\s*모레|내일|모레|글피|today|tonight|(?:the\s+)?day\s+after\s+tomorrow|tomorrow|tmrw?|this(?=\s+(?:morning|afternoon|evening)))" +
        // 30일 · 다음 달 5일 · on the 30th; "30일 동안" is a length
        @"|(?:(?<month>이번|다음|담)\s*달\s*)?(?<dom>\d{1,2})\s*일(?!\s+(?:전|동안|이내|안에|만에|연속|내내)(?![가-힣]))" +
        @"|on\s+the\s+(?<dom>\d{1,2})(?:st|nd|rd|th)" +
        @")(?:\s*(?<part>새벽|아침|점심|낮|저녁|밤|오전|오후)(?=에?(?![가-힣]))|\s+(?<part>morning|afternoon|evening|night)(?![a-z]))?" +
        @"(?:['’]s|에는|에|은|는|날|까지|부터)?(?![가-힣a-z]|\.\w)", RegexOptions.IgnoreCase)]
    private static partial Regex Named();

    /// The days a line names, in their order. A day that is over by its own words ("지난주 금요일") is none.
    public static List<NamedDay> In(string text, DateTime today)
    {
        var days = new List<NamedDay>();
        today = today.Date;
        foreach (Match m in Named().Matches(text))
        {
            var part = m.Groups["part"];
            int bare = part.Success ? text.AsSpan(m.Index, part.Index - m.Index).TrimEnd().Length : m.Length;
            var day = new NamedDay(m.Index, m.Length, bare, null, part.Value.ToLowerInvariant());
            if (Read(m, day, today) is { } read) days.Add(read);
        }
        return days;
    }

    /// `day` with its date and what it asks of the line, or null when the words name no day.
    private static NamedDay? Read(Match m, NamedDay day, DateTime today)
    {
        string Of(string group) => m.Groups[group].Value.ToLowerInvariant();
        if (m.Groups["date"].Success)
        {
            var from = m.Groups["nextyear"].Success ? new DateTime(today.Year + 1, 1, 1) : today;
            var date = ReadDate(m, "date", from, upcoming: true);
            // "24/7" may not be a date at all. A slash date with a year is as explicit as "2월 30일":
            // if it does not exist, a clock beside it must not become an alarm for today.
            return date is null && !m.Groups["y"].Success && m.Groups["date"].Value.Contains('/') ? null : day with { Date = date };
        }
        if (m.Groups["holiday"].Success) return day with { Date = ReadDate(m, "holiday", today, upcoming: true), BesideTimeOnly = true };
        if (m.Groups["count"].Success) return day with { Date = Shift(today, Days(Of("count")), "일") };
        if (m.Groups["n"].Success) return day with { Date = Number(Of("n")) is { } n ? Shift(today, n, Of("u")) : null };
        if (m.Groups["near"].Success)
        {
            string near = Of("near");
            return near == "tonight" ? day with { Date = today, Part = "night" } : day with { Date = today.AddDays(Near(near)) };
        }
        if (m.Groups["dom"].Success) return Number(Of("dom")) is { } dom ? OfMonth(dom, Of("month"), day, today) : day;

        int monday = -(((int)today.DayOfWeek + 6) % 7); // weeks start on Monday, whatever Windows says
        int? weekday = m.Groups["wd"].Success ? Weekday(Of("wd")) : m.Groups["short"].Success ? Weekday(Of("short")) : null;
        if (m.Groups["week"].Success)
        {
            int? week = Of("week") switch
            {
                "이번" or "금" or "this" => 0,
                "다음" or "담" or "차" or "next" => 1,
                "다다음" => 2,
                _ => null,
            };
            if (week is not { } k) return null;
            return day with { Date = today.AddDays(7 * k + (weekday is { } i ? monday + i : 0)) }; // "다음 주" alone: a week from today
        }
        if (weekday is not { } at) return null;
        int ahead = (at + monday + 7) % 7; // 0: today
        return Of("which") switch
        {
            "지난" or "저번" or "last" => null,
            "다음" or "next" => day with { Date = today.AddDays(ahead == 0 ? 7 : ahead) },
            _ => day with { Date = today.AddDays(ahead), Weekly = true, BesideTimeOnly = m.Groups["short"].Success },
        };
    }

    /// The next `dom`th, today's included; months without it are passed over, but not when the line names the month.
    private static NamedDay? OfMonth(int dom, string month, NamedDay day, DateTime today)
    {
        if (dom is < 1 or > 31) return null;
        day = day with { WithTimeOnly = true };
        var first = new DateTime(today.Year, today.Month, 1);
        if (month.Length > 0)
        {
            if (month != "이번") first = first.AddMonths(1);
            return dom > DateTime.DaysInMonth(first.Year, first.Month) ? day : day with { Date = first.AddDays(dom - 1) };
        }
        return day with { Date = NextMonthDay(today, dom) };
    }

    /// The first such day on or after the given date. A 31st is never moved to the 30th.
    internal static DateTime NextMonthDay(DateTime date, int day)
    {
        var first = new DateTime(date.Year, date.Month, 1);
        if (date.Day > day) first = first.AddMonths(1);
        while (day > DateTime.DaysInMonth(first.Year, first.Month)) first = first.AddMonths(1);
        return first.AddDays(day - 1);
    }

    /// `n` days, weeks, months or years on from a day (back with a negative one), or null past what a date holds.
    public static DateTime? Shift(DateTime from, int n, string unit)
    {
        try
        {
            return unit[0] switch
            {
                '일' or 'd' => from.AddDays(n),
                '주' or 'w' => from.AddDays(n * 7),
                '개' or '달' or 'm' => from.AddMonths(n),
                _ => from.AddYears(n),
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    // A decimal digit matched by \d need not be one the invariant number reader accepts.
    private static int? Number(string n) => n switch
    {
        "한" or "a" or "an" or "one" => 1,
        "두" or "two" => 2,
        "세" or "three" => 3,
        _ => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null,
    };

    private static int Days(string count) => count switch
    {
        "하루" => 1,
        "이틀" => 2,
        "사흘" => 3,
        "나흘" => 4,
        "닷새" => 5,
        "엿새" => 6,
        "일주일" => 7,
        "열흘" => 10,
        _ => 15, // 보름
    };

    private static int Near(string word) => word switch
    {
        "오늘" or "금일" or "today" or "this" => 0,
        "내일" or "tomorrow" or "tmr" or "tmrw" => 1,
        "글피" => 3,
        _ => 2, // 모레, 내일모레, the day after tomorrow
    };

    /// 0 on Monday … 6 on Sunday; a weekend starts on its Saturday.
    internal static int Weekday(string word) =>
        word is "말" or "end" ? 5
        : "월화수목금토일".IndexOf(word[0], StringComparison.Ordinal) is >= 0 and var i ? i
        : Array.IndexOf(["mo", "tu", "we", "th", "fr", "sa", "su"], word[..2]);

    /// The date that DatePattern matched inside `group`. With no year: the next occurrence for "until", the last one for
    /// "since", this year for a pair of dates.
    public static DateTime? ReadDate(Match m, string group, DateTime today, bool? upcoming = null)
    {
        var whole = m.Groups[group];
        if (!whole.Success) return null;
        // the named groups of this date: the ones inside its span
        string Part(string name)
        {
            foreach (Capture c in m.Groups[name].Captures)
                if (c.Index >= whole.Index && c.Index + c.Length <= whole.Index + whole.Length) return c.Value;
            return "";
        }
        string word = string.Concat(Part("word").Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();
        int y = 0, mo, d;
        switch (word)
        {
            case "오늘" or "today": return today;
            case "내일" or "tomorrow": return today.AddDays(1);
            case "모레": return today.AddDays(2);
            case "어제" or "yesterday": return today.AddDays(-1);
            case "": break;
            default:
                (mo, d) = Holiday(word);
                if (mo == 0) return null;
                return Next(today, mo, d, upcoming);
        }
        string mn = Part("mn");
        if (mn.Length > 0)
        {
            mo = MonthName(mn);
            if (mo == 0) return null;
        }
        else if (!int.TryParse(Part("m"), NumberStyles.None, CultureInfo.InvariantCulture, out mo)) return null;
        if (!int.TryParse(Part("d"), NumberStyles.None, CultureInfo.InvariantCulture, out d)) return null;
        string ys = Part("y");
        if (ys.Length > 0 && !int.TryParse(ys, NumberStyles.None, CultureInfo.InvariantCulture, out y)) return null;
        if (mo is < 1 or > 12 || d < 1) return null;
        if (ys.Length == 0) return Next(today, mo, d, upcoming);
        if (y is < 1 or > 9999 || d > DateTime.DaysInMonth(y, mo)) return null;
        return new DateTime(y, mo, d);
    }

    /// Skip years without a February 29 rather than silently counting to February 28.
    private static DateTime? Next(DateTime today, int month, int day, bool? upcoming)
    {
        if (day > DateTime.DaysInMonth(2000, month)) return null;
        for (int year = today.Year; year is >= 1 and <= 9999; year += upcoming == true ? 1 : -1)
        {
            if (day <= DateTime.DaysInMonth(year, month))
            {
                var d = new DateTime(year, month, day);
                if (upcoming is null || (upcoming.Value ? d >= today : d <= today)) return d;
            }
            if (upcoming is null) break;
        }
        return null;
    }

    private static (int month, int day) Holiday(string word) => word switch
    {
        "크리스마스" or "성탄절" or "christmas" => (12, 25),
        "새해" or "신정" or "newyear" or "newyears" or "newyear's" or "newyearsday" or "newyear'sday" or "newyearday" => (1, 1),
        "발렌타인데이" or "밸런타인데이" or "valentine" or "valentines" or "valentine's" or "valentinesday" or "valentine'sday" or "valentineday" => (2, 14),
        "화이트데이" or "whiteday" => (3, 14),
        "할로윈" or "halloween" => (10, 31),
        "빼빼로데이" => (11, 11),
        "어린이날" => (5, 5),
        "삼일절" => (3, 1),
        "현충일" => (6, 6),
        "제헌절" => (7, 17),
        "광복절" => (8, 15),
        "개천절" => (10, 3),
        "한글날" => (10, 9),
        _ => (0, 0),
    };

    private static int MonthName(string name)
    {
        string n = name.ToLowerInvariant();
        string[] months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };
        int i = Array.FindIndex(months, x => n.StartsWith(x, StringComparison.Ordinal));
        // the whole word must be the month (or its short form): "march" yes, "marching" no
        return i >= 0 && CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(i + 1).StartsWith(n, StringComparison.OrdinalIgnoreCase) ? i + 1 : n == "sept" ? 9 : 0;
    }
}
