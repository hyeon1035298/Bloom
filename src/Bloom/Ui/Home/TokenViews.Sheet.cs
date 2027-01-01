using System;
using System.Globalization;
using System.Linq;
using Bloom.Ai;

namespace Bloom.Ui;

/// How the token sheet (TokenSheet) says the kinds of tokens, their shares and the days it covers.
internal static partial class TokenViews
{
    public static string TokensWord => Tr("토큰", "Tokens");

    /// The kinds of tokens in the order the sheet has them, and how many of each a sum holds.
    public static string[] KindNames => [Tr("입력", "Input"), Tr("출력", "Output"), Tr("캐시 읽기", "Cache reads"), Tr("캐시 쓰기", "Cache writes")];

    public static long[] CountsOf(TokenCounts k) => [k.Input, k.Output, k.CacheRead, k.CacheWrite + k.CacheWriteLong];

    /// All of kind `at`: its whole number and its share to a tenth of a percent.
    public static string KindTip(TokenCounts k, int at) => Kinds(k).ElementAt(at) + "\n" + ShareLine((double)CountsOf(k)[at] / Math.Max(1, k.Total));

    /// What the numbers cover: "오늘까지 30일".
    public static string Covers(TokenView v) => Long(v.Period);

    public static string Covers(TokenPeriod p) => Long(p);

    /// The first and the last day of a view, or its hours.
    public static string Span(TokenView v) => v.Period == TokenPeriod.Day ? $"{Hour(v.From)} – {Hour(v.To)}" : $"{Day(v.From)} – {Day(v.To)}";

    /// The tokens of an hour of the last 24, or of a day of any longer period, whatever its bars stand for.
    public static string Average(TokenView v)
    {
        if (v.Period == TokenPeriod.Day) return PerHour(v.Sum.Total / Math.Max(1, v.Bars.Count));
        return PerDay(v.Sum.Total / Math.Max(1, (v.To.AddTicks(-1).Date - v.From.Date).Days + 1)); // To may be the midnight today ends at
    }

    private static string PerHour(long n) => Tr($"시간당 평균 {Whole(n)}", $"Avg. {Whole(n)} / hour");

    private static string PerDay(long n) => Tr($"하루 평균 {Whole(n)}", $"Avg. {Whole(n)} / day");

    /// A view's part of the last 30 days, in a few letters and in words.
    public static (string Words, string Tip) OfMonth(double share) => ($"{Short(TokenPeriod.Month)}  {InWhole(share * 100, share > 0)}", Long(TokenPeriod.Month) + "\n" + ShareLine(share));

    /// The percents of `counts`, whole and 100 together: those cut the most by rounding down are rounded up. One that is less
    /// than one percent says so, as it is not nothing.
    public static string[] Shares(double[] counts)
    {
        double sum = counts.Sum();
        if (sum <= 0) return [.. counts.Select(_ => InWhole(0, false))];
        double[] exact = [.. counts.Select(c => 100 * c / sum)], whole = [.. exact.Select(Math.Floor)];
        int left = 100 - (int)whole.Sum();
        foreach (int i in Enumerable.Range(0, counts.Length).OrderByDescending(i => exact[i] - whole[i]).Take(left)) whole[i]++;
        return [.. whole.Select((w, i) => InWhole(w, counts[i] > 0))];
    }

    private static string InWhole(double percent, bool any) => any && percent < 1 ? "<1%" : Math.Round(percent).ToString("0", CultureInfo.InvariantCulture) + "%";
}
