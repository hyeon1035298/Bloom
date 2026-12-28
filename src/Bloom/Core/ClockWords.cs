using System;
using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Bloom.Core;

/// The times of day people write: "15:30", "오후 3시 반", "저녁 7시", "3:30pm", "3pm". A bare number ("2 apples") is none.
internal static partial class ClockWords
{
    [GeneratedRegex(
        @"(?:\bat\s+|@\s*)?(?<![\d:+])(?:(?<half>오전|오후|\bam|\bpm)에?\s*|(?<![가-힣])(?<part>새벽|아침|점심|낮|저녁|밤)에?\s*(?=[0-9]{1,2}\s*(?::[0-9]|시(?!간))))?" +
        @"(?<h>[0-9]{1,2})(?::(?<min>[0-9]{2})(?!\d|:\d)|\s*(?<si>시)(?!간)(?:\s*(?<min>[0-9]{1,2})\s*분|\s*(?<thirty>반))?)?(?:\s*(?<ampm>am|pm)\b)?(?!\d|:\d)" +
        @"(?:쯤?(?:에는|에|까지|부터)?(?![가-힣]))?", RegexOptions.IgnoreCase)]
    private static partial Regex Clock();

    /// Read only where the line is known to ask for a time: elsewhere "look at 3 pictures" and "midnight" are searches.
    [GeneratedRegex(@"\bat\s+(?<h>[0-9]{1,2})(?=[\s,]|$)|(?:\bat\s+)?(?<![가-힣a-z])(?:(?<noon>정오|noon)|(?<midnight>자정|midnight))(?:에|까지)?(?![가-힣a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Loose();

    /// Digits that were meant as a time, for a line whose time could not be read ("15:301").
    [GeneratedRegex(@"\d\s*:\s*\d|\d\s*시(?!간)|\d\s*(?:am|pm)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Attempt();

    public static bool Tried(string text) => Attempt().IsMatch(text);

    // A bare number cannot be a clock. Don't make a match for every number of a long duration.
    private static readonly SearchValues<string> ClockMarks = SearchValues.Create(
        [":", "시", "오전", "오후", "am", "pm", "at", "정오", "noon", "자정", "midnight"], StringComparison.OrdinalIgnoreCase);

    /// The first time in the line, or null. `asked`: the line is known to ask for one.
    public static NamedTime? In(string text, bool asked)
    {
        if (!QuickReject.HasAny(text, ClockMarks)) return null;
        foreach (Match m in Clock().Matches(text))
        {
            string half = m.Groups["half"].Value.ToLowerInvariant(), ampm = m.Groups["ampm"].Value.ToLowerInvariant();
            bool colon = m.Groups["min"].Success && !m.Groups["si"].Success;
            if (!colon && !m.Groups["si"].Success && half.Length == 0 && ampm.Length == 0) continue;
            var hour = m.Groups["h"];
            int h = Of(hour);
            return new NamedTime(m.Index, m.Length, h, m.Groups["min"].Success ? Of(m.Groups["min"]) : m.Groups["thirty"].Success ? 30 : 0, half + ampm + m.Groups["part"].Value)
            {
                Colon = colon,
                LeadingZero = hour.Value.StartsWith('0'),
                // "오후 15시" and "오전 0시" are said, "13pm" is not
                Impossible = half.Length > 0 && ampm.Length > 0 || half.Length + ampm.Length > 0 && h is < 1 or > 12 && !(half == "오후" && h > 12 || half == "오전" && h == 0),
            };
        }
        if (!asked || Loose().Match(text) is not { Success: true } loose) return null;
        return loose.Groups["h"].Success ? new NamedTime(loose.Index, loose.Length, Of(loose.Groups["h"]), 0, "")
            : new NamedTime(loose.Index, loose.Length, loose.Groups["noon"].Success ? 12 : 24, 0, "");
    }

    private static int Of(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);

    /// How far into its day the time is, or null when no clock shows it. Midnight ("24시", "밤 12시", "자정") is the end of
    /// the day it is named with, and "밤 1시" the small hours after it: both are past 24 hours. `dayPart`: the word that came
    /// with the day ("금요일 저녁"), for a time that says none itself. On a named day an hour from 1 to 6 with no such word
    /// is in the afternoon.
    public static TimeSpan? IntoDay(NamedTime t, string dayPart, bool dayNamed)
    {
        int h = t.Hour;
        if (t.Impossible || t.Minute > 59 || h > 24 || h == 24 && t.Minute > 0) return null;
        if (h is > 0 and <= 12)
            h = (t.Part.Length > 0 ? t.Part : dayPart) switch
            {
                "오전" or "am" or "새벽" => h % 12,
                "오후" or "pm" or "afternoon" => h % 12 + 12,
                "저녁" or "evening" => h + 12,
                "밤" or "night" => h < 5 ? h + 24 : h + 12,
                "점심" or "낮" => h < 7 ? h + 12 : h,
                "아침" or "morning" => h,
                _ => dayNamed && h < 7 && !t.LeadingZero ? h + 12 : h,
            };
        return new TimeSpan(h, t.Minute, 0);
    }

    /// The same hour of the other half of the day may be meant: nothing in the line says which.
    public static bool EitherHalf(NamedTime t, string dayPart, bool dayNamed) =>
        t.Part.Length + dayPart.Length == 0 && t.Hour is > 0 and < 12 && !(dayNamed ? t.LeadingZero : t.Colon);

    /// The time of a day named with none.
    public static TimeSpan Usual(string dayPart) => TimeSpan.FromHours(dayPart switch
    {
        "새벽" => 6,
        "점심" or "낮" => 12,
        "오후" or "afternoon" => 15,
        "저녁" or "evening" => 18,
        "밤" or "night" => 20,
        _ => 9,
    });
}
