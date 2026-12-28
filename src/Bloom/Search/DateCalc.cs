using System;
using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Search;

/// Day counting in the search line, answered on the calculator card:
/// "100일 뒤" / "3주 후 무슨 요일" / "in 3 weeks" → the date and its weekday; "크리스마스까지" / "12월 25일까지 며칠" /
/// "days until 2026-12-25" → D-77; "2026-03-01부터" / "days since 3/1" → +222일 (223일째);
/// "2026-01-01 ~ 2026-12-25" → 358일; "2026-12-25" / "10월 9일 무슨 요일" → its weekday and D-day.
/// A bare "12/25" stays maths (12 ÷ 25); slashes need a word around them.
internal static partial class DateCalc
{
    private static string Caption => Tr("날짜 계산", "Date Calculation");

    private const string DatePattern = DayWords.DatePattern;

    /// The start of each DatePattern `word` (a date named without a digit); every other pattern needs a digit, so a line
    /// with neither is no date question.
    private static readonly SearchValues<string> DateWords = SearchValues.Create(
        ["오늘", "today", "내일", "tomorrow", "모레", "어제", "yesterday", "크리스마스", "성탄절", "christmas", "새해", "신정", "new", "발렌타인", "밸런타인",
         "valentine", "화이트", "white", "할로윈", "halloween", "빼빼로", "어린이날", "삼일절", "현충일", "제헌절", "광복절", "개천절", "한글날", "주차", "week"],
        StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^\s*(?:오늘\s*(?:부터|에서)?\s*)?(?<n>\d{1,5})\s*(?<u>일|주|주일|개월|달|년|days?|weeks?|months?|years?)\s*(?<dir>뒤|후|전|이후|later|from\s+now|from\s+today|ago|before)\s*(?:은|는|이|가)?\s*(?:무슨|몇)?\s*(?:요일|날|며칠)?\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetKo();

    [GeneratedRegex(@"^\s*in\s+(?<n>\d{1,5})\s*(?<u>days?|weeks?|months?|years?)\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetIn();

    [GeneratedRegex(@"^\s*(?:d\s*-?\s*day\s+|days?\s+(?:until|till|to|left\s+until)\s+|how\s+many\s+days\s+(?:until|till|to)\s+)(?<a>" + DatePattern + @")\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UntilEn();

    [GeneratedRegex(@"^\s*(?<a>" + DatePattern + @")\s*(?:까지|디데이|d\s*-?\s*day)\s*(?:며칠|몇\s*일|남은\s*날|얼마나|남았|d\s*-?\s*day)?\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UntilKo();

    [GeneratedRegex(@"^\s*(?:days?\s+since|since)\s+(?<a>" + DatePattern + @")\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SinceEn();

    [GeneratedRegex(@"^\s*(?<a>" + DatePattern + @")\s*(?:부터|이후로?|에서)\s*(?:오늘까지|지금까지)?\s*(?:며칠|몇\s*일|얼마나)?\s*(?:지났|됐|째)?\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SinceKo();

    [GeneratedRegex(@"^\s*(?:between\s+)?(?<a>" + DatePattern + @")\s*(?:~|부터|-\s|–|to|and|→|->)\s*(?<b>" + DatePattern + @")\s*(?:까지)?\s*(?:며칠|몇\s*일)?\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Between();

    [GeneratedRegex(@"^\s*(?:what\s+day\s+is\s+)?(?<a>" + DatePattern + @")\s*(?:은|는|이|가)?\s*(?:무슨|몇)?\s*(?:요일|weekday|day\s+of\s+(?:the\s+)?week)?\s*\??\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    [GeneratedRegex(@"^(?:(?:이번\s*주\s*(?:몇\s*)?|몇\s*)주차|(?:this\s+)?week\s+number|what\s+week\s+is\s+it)\s*\??$", RegexOptions.IgnoreCase)]
    private static partial Regex WeekNumber();

    public static CalcAnswer? Evaluate(string input, DateTime? now = null)
    {
        string t = input.Trim();
        if (t.Length is < 2 or > 60) return null;
        if (!QuickReject.HasDigit(t) && !QuickReject.HasAny(t, DateWords)) return null;
        DateTime today = (now ?? DateTime.Now).Date;
        if (!char.IsDigit(t[0]) && WeekNumber().IsMatch(t))
        {
            int number = ISOWeek.GetWeekOfYear(today);
            return new CalcAnswer { Caption = Caption, Expr = t, Value = $"{ISOWeek.GetYear(today):D4}-W{number:D2}", Copy = number.ToString(CultureInfo.InvariantCulture) };
        }
        var m = OffsetKo().Match(t);
        if (!m.Success) m = OffsetIn().Match(t);
        if (m.Success) return Offset(m, today, t);
        if ((m = UntilEn().Match(t)).Success || (m = UntilKo().Match(t)).Success)
            return DayWords.ReadDate(m, "a", today, upcoming: true) is { } until ? Until(until, today, t) : null;
        if ((m = SinceEn().Match(t)).Success || (m = SinceKo().Match(t)).Success)
            return DayWords.ReadDate(m, "a", today, upcoming: false) is { } since ? Since(since, today, t) : null;
        if ((m = Between().Match(t)).Success && DayWords.ReadDate(m, "a", today) is { } a && DayWords.ReadDate(m, "b", today) is { } b)
        {
            int days = (int)(b - a).TotalDays;
            return new CalcAnswer { Caption = Caption, Expr = $"{Long(a)} → {Long(b)}", Value = Tr($"{Math.Abs(days):#,0}일", $"{Math.Abs(days):#,0} days"), Copy = Math.Abs(days).ToString(CultureInfo.InvariantCulture), Detail = Tr($"첫날 포함 {Math.Abs(days) + 1:#,0}일, {Weeks(Math.Abs(days))}", $"{Math.Abs(days) + 1:#,0} days inclusive, {Weeks(Math.Abs(days))}") };
        }
        // a date alone: only when it can't be anything else (a slash date or a bare number is maths)
        if ((m = Weekday().Match(t)).Success && (t.Contains('요') || t.Contains("day", StringComparison.OrdinalIgnoreCase) || !t.Contains('/')) && !IsOnlyWord(m))
            return DayWords.ReadDate(m, "a", today, upcoming: true) is { } d ? Day(d, today) : null;
        return null;
    }

    private static bool IsOnlyWord(Match m) => m.Groups["word"].Success && m.Groups["word"].Value.Length == m.Groups["a"].Value.Length && !m.Value.Contains('요');

    private static CalcAnswer? Offset(Match m, DateTime today, string expr)
    {
        if (!int.TryParse(m.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return null;
        bool back = m.Groups["dir"].Value.ToLowerInvariant() is "전" or "ago" or "before";
        if (DayWords.Shift(today, back ? -n : n, m.Groups["u"].Value.ToLowerInvariant()) is not { } d) return null;
        int days = (int)(d - today).TotalDays;
        return new CalcAnswer
        {
            Caption = Caption,
            Expr = expr,
            Value = Long(d),
            Copy = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Detail = back ? Tr($"오늘부터 {-days:#,0}일 전", $"{-days:#,0} days ago from today") : Tr($"오늘부터 {days:#,0}일 뒤, D-{days}", $"{days:#,0} days from today, D-{days}"),
        };
    }

    private static CalcAnswer Until(DateTime d, DateTime today, string expr)
    {
        int days = (int)(d - today).TotalDays;
        string value = days == 0 ? "D-Day" : days > 0 ? $"D-{days:#,0}" : $"D+{-days:#,0}";
        return new CalcAnswer
        {
            Caption = Caption,
            Expr = expr,
            Value = value,
            Copy = Math.Abs(days).ToString(CultureInfo.InvariantCulture),
            Detail = Long(d) + ", " + (days == 0 ? Tr("오늘", "Today") : days > 0 ? Tr($"{days:#,0}일 남음, {Weeks(days)}", $"{days:#,0} days left, {Weeks(days)}") : Tr($"{-days:#,0}일 경과", $"{-days:#,0} days elapsed")),
        };
    }

    private static CalcAnswer Since(DateTime d, DateTime today, string expr)
    {
        int days = (int)(today - d).TotalDays;
        if (days < 0) return Until(d, today, expr);
        return new CalcAnswer
        {
            Caption = Caption,
            Expr = expr,
            Value = Tr($"{days:#,0}일 경과", $"{days:#,0} days elapsed"),
            Copy = days.ToString(CultureInfo.InvariantCulture),
            Detail = Tr($"오늘이 {days + 1:#,0}일째, {Long(d)}부터", $"Day {days + 1:#,0} today, since {Long(d)}"),
        };
    }

    private static CalcAnswer Day(DateTime d, DateTime today)
    {
        int days = (int)(d - today).TotalDays;
        return new CalcAnswer
        {
            Caption = Caption,
            Expr = d.ToString(Tr("yyyy. M. d.", "MMM d, yyyy"), Lang.Culture),
            Value = d.ToString("dddd", Lang.Culture),
            Copy = d.ToString("dddd", Lang.Culture),
            Detail = days == 0 ? Tr("오늘", "Today") : days > 0 ? $"D-{days:#,0}, {Long(d)}" : $"D+{-days:#,0}, {Long(d)}",
        };
    }

    private static string Long(DateTime d) => d.ToString(Tr("yyyy년 M월 d일 (ddd)", "MMM d, yyyy (ddd)"), Lang.Culture);

    private static string Weeks(int days) => days < 14
        ? Tr($"{days}일", $"{days} days")
        : days % 7 == 0 ? Tr($"{days / 7}주", $"{days / 7}w") : Tr($"{days / 7}주 {days % 7}일", $"{days / 7}w {days % 7}d");
}
