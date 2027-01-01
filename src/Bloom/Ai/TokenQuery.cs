using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// A period's numbers made from the index's sums (TokenStats.Query; nothing else is read). The bars' bounds are in
/// local time: Day → the 24 hours up to now (the last one the hour now runs in), Week / Month → the last 7 / 30 days
/// counting today, Quarter → the last 90 days in weeks from Monday (the first week only from the 90 days' start), All →
/// from the first day counted, by day up to 60 days and by month after. The sums, the bars, the models' lines and the
/// sessions' (with what no session holds) all cover the same span, so they add up to each other.
internal static class TokenQuery
{
    /// The All period goes by day up to this many days, by month after.
    public const int AllDays = 60;

    /// `buckets` summed for `period` as it stands at `now` (UTC) in `zone`; `price` gives a model's price (by its
    /// provider and name) or null. Zero session rows skips the ranking altogether (summary, chart and model blocks).
    public static TokenView Make(IReadOnlyList<TokenBucket> buckets, Func<string, string, TokenPrice?> price, TokenPeriod period, DateTime now, TimeZoneInfo zone, int sessionLimit = int.MaxValue)
    {
        now = DateTime.SpecifyKind(now, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(now, zone);
        var today = local.Date;
        var hour = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerHour, DateTimeKind.Utc);
        TokenUnit unit;
        DateTime from; // UTC: what counts starts here
        var starts = new List<DateTime>(); // the bars' starts, UTC
        switch (period)
        {
            case TokenPeriod.Day:
                unit = TokenUnit.Hour;
                for (int i = 23; i >= 0; i--) starts.Add(hour.AddHours(-i));
                from = starts[0];
                break;
            case TokenPeriod.Week or TokenPeriod.Month:
                unit = TokenUnit.Day;
                int days = period == TokenPeriod.Week ? 7 : 30;
                for (int i = days - 1; i >= 0; i--) starts.Add(ToUtc(today.AddDays(-i), zone));
                from = starts[0];
                break;
            case TokenPeriod.Quarter:
                unit = TokenUnit.Week;
                var first = today.AddDays(-89);
                from = ToUtc(first, zone);
                for (var d = first.AddDays(-(((int)first.DayOfWeek + 6) % 7)); d <= today; d = d.AddDays(7)) starts.Add(ToUtc(d, zone));
                break;
            default:
                var start = buckets.Count == 0 ? today : TimeZoneInfo.ConvertTimeFromUtc(buckets.Min(b => b.Hour), zone).Date;
                if (start > today) start = today;
                if ((today - start).Days + 1 <= AllDays)
                {
                    unit = TokenUnit.Day;
                    for (var d = start; d <= today; d = d.AddDays(1)) starts.Add(ToUtc(d, zone));
                }
                else
                {
                    unit = TokenUnit.Month;
                    for (var d = new DateTime(start.Year, start.Month, 1); d <= today; d = d.AddMonths(1)) starts.Add(ToUtc(d, zone));
                }
                from = ToUtc(start, zone);
                break;
        }
        // The index is hourly. No period includes hours ahead of the clock, even within today.
        var end = hour.AddHours(1);

        var bars = new TokenCounts[starts.Count];
        var barCost = new double[starts.Count];
        var barUnpriced = new (long Tokens, long Calls)[starts.Count];
        var barSplit = new TokenSplit[starts.Count];
        var prices = new Dictionary<(string Provider, string Model), TokenPrice?>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal); // a model's name without its date tail
        var models = new Dictionary<(string Provider, string Model), ModelSum>();
        var sessions = sessionLimit > 0 ? new Dictionary<TokenSessionInfo, SessionSum>(ReferenceEqualityComparer.Instance) : null;
        TokenCounts sum = default, none = default;
        double cost = 0;
        foreach (var b in buckets)
        {
            if (b.Hour < from || b.Hour >= end) continue;
            int i = starts.BinarySearch(b.Hour);
            if (i < 0) i = ~i - 1;
            if (i < 0) i = 0; // the first week starts before `from`; nothing before `from` gets here
            if (!prices.TryGetValue((b.Provider, b.Model), out var p)) prices[(b.Provider, b.Model)] = p = price(b.Provider, b.Model);
            if (!names.TryGetValue(b.Model, out string? name)) names[b.Model] = name = TokenPrices.WithoutDate(b.Model);
            double c = p?.Cost(b.Counts, b.Variant) ?? 0;
            int effort = (int)b.Variant.Effort();
            bars[i] += b.Counts;
            barCost[i] += c;
            if (p is null)
            {
                barUnpriced[i].Tokens += b.Counts.Total;
                barUnpriced[i].Calls += b.Counts.Calls;
            }
            barSplit[i] = barSplit[i].With(b.Provider, b.Model, b.Counts.Total);
            sum += b.Counts;
            cost += c;
            if (!models.TryGetValue((b.Provider, name), out var m)) models[(b.Provider, name)] = m = new ModelSum();
            m.Counts += b.Counts;
            m.Cost += c;
            m.Priced &= p is not null;
            m.Efforts[effort] += b.Counts.Total;
            if (b.Session is not { } info)
            {
                none += b.Counts;
                continue;
            }
            if (sessions is null) continue;
            if (!sessions.TryGetValue(info, out var s)) sessions[info] = s = new SessionSum { First = b.Hour, Last = b.Hour };
            s.Counts += b.Counts;
            if (p is null) s.Unpriced += b.Counts.Total;
            else
            {
                s.Cost += c;
                s.Priced = true;
            }
            if (b.Hour < s.First) s.First = b.Hour;
            if (b.Hour > s.Last) s.Last = b.Hour;
        }

        int unpriced = 0;
        long unpricedTokens = 0;
        var lines = new List<TokenModel>(models.Count);
        foreach (var ((provider, model), m) in models)
        {
            if (!m.Priced)
            {
                unpriced++;
                unpricedTokens += m.Counts.Total;
            }
            lines.Add(new TokenModel(provider, model, m.Counts, m.Priced ? m.Cost : null, Share(m.Counts, sum)) { Efforts = Efforts(m.Efforts) });
        }
        lines.Sort((a, b) => b.Counts.Total != a.Counts.Total ? b.Counts.Total.CompareTo(a.Counts.Total) : string.CompareOrdinal(a.Model, b.Model));
        var barList = new TokenBar[starts.Count];
        for (int i = 0; i < starts.Count; i++)
            barList[i] = new TokenBar(TimeZoneInfo.ConvertTimeFromUtc(starts[i], zone), bars[i], barCost[i])
            {
                ByAi = barSplit[i],
                UnpricedTokens = barUnpriced[i].Tokens,
                UnpricedCalls = barUnpriced[i].Calls,
            };
        var view = new TokenView(period, TimeZoneInfo.ConvertTimeFromUtc(from, zone), local, sum, cost, unpriced, unpricedTokens, lines, unit, barList) { NoSession = none };
        if (sessions is not { Count: > 0 }) return view;

        // Rank the small sums first. Only rows that can be read need model names and effort arrays; the
        // dictionaries and the index are not retained by the view.
        var ranked = sessions.ToArray();
        Array.Sort(ranked, static (a, b) => a.Value.Counts.Total != b.Value.Counts.Total
            ? b.Value.Counts.Total.CompareTo(a.Value.Counts.Total) : string.CompareOrdinal(a.Key.Id, b.Key.Id));
        int keep = Math.Min(sessionLimit, ranked.Length);
        var rows = new TokenSession[keep];
        for (int i = 0; i < keep; i++) ranked[i].Value.Detail = new SessionDetail();
        foreach (var b in buckets)
        {
            if (b.Hour < from || b.Hour >= end || b.Session is not { } info || sessions[info].Detail is not { } detail) continue;
            string name = names[b.Model];
            detail.Models[name] = detail.Models.GetValueOrDefault(name) + b.Counts.Total;
            detail.Efforts[(int)b.Variant.Effort()] += b.Counts.Total;
        }
        var other = (Tokens: 0L, Unpriced: 0, Costs: new double[ranked.Length - keep]);
        for (int i = 0; i < ranked.Length; i++)
        {
            var (info, s) = ranked[i];
            if (s.Detail is not { } detail)
            {
                other.Tokens += s.Counts.Total;
                other.Costs[i - keep] = s.Cost;
                if (!s.Priced) other.Unpriced++;
                continue;
            }
            var used = detail.Models.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => (Model: u.Key, Tokens: u.Value)).ToArray();
            rows[i] = new TokenSession(info.Provider, info.Id, info.Bloom ? null : info.Title, info.Folder, info.Bloom, s.Counts, s.Priced ? s.Cost : null, s.Unpriced,
                Share(s.Counts, sum), TimeZoneInfo.ConvertTimeFromUtc(s.First, zone), TimeZoneInfo.ConvertTimeFromUtc(s.Last, zone), used, Efforts(detail.Efforts));
        }
        return view with { Sessions = rows, OtherSessions = other };
    }

    private static double Share(TokenCounts part, TokenCounts sum) => sum.Total == 0 ? 0 : (double)part.Total / sum.Total;

    // Storage order is fixed by the index. Display order follows the model picker.
    private static readonly TokenEffort[] EffortOrder = [TokenEffort.Persistent, TokenEffort.Ultra, TokenEffort.Max, TokenEffort.XHigh,
        TokenEffort.High, TokenEffort.Medium, TokenEffort.Low, TokenEffort.Minimal, TokenEffort.None, TokenEffort.Unknown];

    /// Tokens by effort (indexed by TokenEffort) as a list: the highest effort first, Unknown last, none of 0 tokens.
    private static (TokenEffort Effort, long Tokens)[] Efforts(long[] tokens)
    {
        var list = new List<(TokenEffort, long)>();
        foreach (var effort in EffortOrder)
            if (tokens[(int)effort] > 0) list.Add((effort, tokens[(int)effort]));
        return [.. list];
    }

    /// The effort slots of a sum: one per value TokenVariants can carry.
    private const int EffortSlots = 16;

    /// One model's line as it is summed.
    private sealed class ModelSum
    {
        public TokenCounts Counts;
        public double Cost;
        public bool Priced = true;
        public readonly long[] Efforts = new long[EffortSlots];
    }

    /// One session's line as it is summed (First, Last: UTC hours; Priced: a model of it has a price).
    private sealed class SessionSum
    {
        public TokenCounts Counts;
        public double Cost;
        public bool Priced;
        public long Unpriced;
        public DateTime First, Last;
        public SessionDetail? Detail;
    }

    private sealed class SessionDetail
    {
        public readonly Dictionary<string, long> Models = new(StringComparer.Ordinal);
        public readonly long[] Efforts = new long[EffortSlots];
    }

    /// The UTC moment of a local day's or month's start; a start that a clock change skips is taken an hour on.
    private static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
