using System;
using System.Collections.Generic;

namespace Bloom.Ai;

/// Today, the 30 calendar days including today, and all time. Costs are the priced portion in USD;
/// Unpriced counts tokens, not models. Days end today and cover at most 38 weeks, not the lifetime total.
internal sealed record TokenLedger(long Latest, long Month, long Total, double Cost, double LatestCost,
    long Unpriced, long LatestUnpriced, IReadOnlyList<TokenDay> Days)
{
    internal const int MaxDays = 38 * 7;
    private const int MonthDays = 30;

    // Demo days are emitted only when there were calls. Live buckets carry the count separately from tokens.
    internal readonly record struct Entry(DateTime Date, string? Kind, long Tokens, double? Cost, bool HasCalls = true);

    internal static Snapshot FromBuckets(IReadOnlyList<TokenBucket> buckets, DateTime now, TimeZoneInfo zone)
    {
        return new Snapshot(TimeZoneInfo.ConvertTimeFromUtc(now, zone).Date, Entries());

        IEnumerable<Entry> Entries()
        {
            var rates = new Dictionary<(string Provider, string Model), (string? Kind, TokenPrice? Price)>();
            foreach (var b in buckets)
            {
                if (b.Hour > now) continue;
                if (!rates.TryGetValue((b.Provider, b.Model), out var rate))
                    rates[(b.Provider, b.Model)] = rate = (TokenSplit.KindOf(b.Provider, b.Model), TokenPrices.Of(b.Provider, b.Model));
                // Past TokenIndex.HourDays only the UTC day's noon survives. Keep the same local day as TokenQuery.
                var date = TimeZoneInfo.ConvertTimeFromUtc(b.Hour, zone).Date;
                yield return new Entry(date, rate.Kind, b.Counts.Total, rate.Price?.Cost(b.Counts, b.Variant), b.Counts.Calls > 0);
            }
        }
    }

    /// One pass for every selector. Only kinds found in the sums occupy slots, never arbitrary caller strings.
    internal sealed class Snapshot
    {
        private readonly TokenLedger all;
        private readonly Dictionary<string, TokenLedger> byKind = new(StringComparer.Ordinal);
        private TokenLedger? empty;
        public bool HasCalls { get; }

        public Snapshot(DateTime today, IEnumerable<Entry> entries)
        {
            var combined = new Sum(today);
            var parts = new Dictionary<string, Sum>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry.HasCalls) HasCalls = true;
                int i = MaxDays - 1 - (today - entry.Date).Days;
                combined.Add(i, entry);
                if (entry.Kind is not { } kind) continue;
                if (!parts.TryGetValue(kind, out var part)) parts[kind] = part = new Sum(today);
                part.Add(i, entry);
            }
            all = combined.Finish();
            foreach (var (kind, part) in parts) byKind[kind] = part.Finish();
        }

        public TokenLedger For(string? kind)
        {
            if (kind is null) return all;
            if (byKind.TryGetValue(kind, out var part)) return part;
            return empty ??= new Sum(all.Days[^1].Date).Finish();
        }
    }

    private sealed class Sum(DateTime today)
    {
        private readonly TokenDay[] days = Calendar(today, MaxDays);
        private long total, unpriced;
        private double cost;

        public void Add(int index, Entry entry)
        {
            long missing = entry.Cost is null ? entry.Tokens : 0;
            total += entry.Tokens;
            cost += entry.Cost ?? 0;
            unpriced += missing;
            if (index is < 0 or >= MaxDays) return;
            var day = days[index];
            days[index] = new(day.Date, day.Tokens + entry.Tokens, day.Cost + (entry.Cost ?? 0), day.Unpriced + missing);
        }

        public TokenLedger Finish() => FromDays(days, total, cost, unpriced);
    }

    private static TokenDay[] Calendar(DateTime today, int count)
    {
        var days = new TokenDay[count];
        for (int i = 0; i < count; i++) days[i] = new(today.AddDays(i + 1 - count), 0, 0, 0);
        return days;
    }

    private static TokenLedger FromDays(TokenDay[] days, long total, double cost, long unpriced)
    {
        long month = 0;
        for (int i = Math.Max(0, days.Length - MonthDays); i < days.Length; i++) month += days[i].Tokens;
        var last = days[^1];
        return new(last.Tokens, month, total, cost, last.Cost, unpriced, last.Unpriced, Array.AsReadOnly(days));
    }

    /// Other QA sources may have only monthly All bars. Never spread them over days or apportion their cost by tokens.
    internal static TokenLedger FromViews(TokenView all, TokenView month, string? kind)
    {
        var today = month.To.Date;
        var daily = all.Unit == TokenUnit.Day && all.From < month.From ? all : month;
        var days = Calendar(today, Math.Clamp((today - daily.From.Date).Days + 1, MonthDays, MaxDays));
        if (daily.Unit == TokenUnit.Day)
        {
            foreach (var b in daily.Bars)
            {
                int i = days.Length - 1 - (today - b.Start.Date).Days;
                if (i < 0 || i >= days.Length) continue;
                if (kind is null)
                {
                    long tokens = b.Counts.Total;
                    long missing = b.UnpricedTokens >= 0 ? b.UnpricedTokens
                        : tokens == 0 || daily.UnpricedTokens == 0 ? 0
                        : daily.UnpricedTokens == daily.Sum.Total ? tokens
                        : tokens == daily.Sum.Total ? daily.UnpricedTokens : -1;
                    days[i] = new(days[i].Date, tokens, b.Cost, missing);
                }
                else
                {
                    long tokens = Split(b.ByAi, kind);
                    days[i] = new(days[i].Date, tokens, 0, tokens);
                }
            }
        }

        if (kind is null) return FromDays(days, all.Sum.Total, all.Cost, all.UnpricedTokens);
        long total = 0, unpriced = 0;
        double cost = 0;
        foreach (var m in all.Models)
        {
            if (TokenSplit.KindOf(m.Provider, m.Model) != kind) continue;
            total += m.Counts.Total;
            if (m.Cost is { } usd) cost += usd;
            else unpriced += m.Counts.Total;
        }
        if (all.Models.Count == 0)
        {
            foreach (var b in all.Bars) total += Split(b.ByAi, kind);
            unpriced = total;
        }
        return FromDays(days, total, cost, unpriced);

        static long Split(TokenSplit split, string kind) => kind switch
        {
            "claude" => split.Claude,
            "chatgpt" => split.ChatGpt,
            "gemini" => split.Gemini,
            _ => 0,
        };
    }
}
