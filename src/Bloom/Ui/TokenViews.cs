using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// What the token blocks of the home (Ai\TokenStats) show of a period, as TokenBlock and TokenRows lay it out: what it cost
/// with its tokens, calls and cache hits, the models that used the most, the sessions that used the most, and the choice of
/// the period. Each reads the TokenView it is given and nothing else, so the kept home's key changes only with the numbers.
/// The words are in TokenViews.Words.cs.
internal static partial class TokenViews
{
    public const string Summary = "tokens", Chart = "tokenchart", Models = "tokenmodels";

    /// The word for what a period cost, and all of it in words, with the models that have no price.
    public static string CostWord => Tr("환산액", "Est. Cost");

    public static (string Value, string Label, string Tip) CostFact(TokenView v)
    {
        var estimate = TokenEstimate.Of(v);
        return (estimate.Compact, estimate.Note ?? CostWord, CostTip(v));
    }

    public static string CostTip(TokenView v)
    {
        string priced = TokenEstimate.Of(v).Tip(apiRates: true);
        if (v.Unpriced > 0) priced += "\n" + UnpricedWords(v) + "\n" + Tr("설정 > AI 계정 > 가격표 고치기에서 가격을 넣을 수 있습니다", "You can set model prices in Settings > AI Accounts > Edit Pricing");
        return priced;
    }

    /// The numbers beside the cost: the tokens, the calls and the cache hits, each with its word and its whole figures.
    public static (string Value, string Label, string Tip)[] Others(TokenCounts s) =>
    [
        (Count(s.Total), Tr("토큰", "Tokens"), Tr($"토큰 {Whole(s.Total)}", $"{Whole(s.Total)} tokens") + "\n" + string.Join("\n", Kinds(s))),
        (Count(s.Calls), Tr("호출", "Calls"), s.Calls == 1 ? Tr("호출 1", "1 call") : Tr($"호출 {Whole(s.Calls)}", $"{Whole(s.Calls)} calls")),
        (Percent(s.HitRate), Tr("캐시 적중", "Cache Hit"), Tr($"보낸 입력 {Whole(s.Prompt)} 중 캐시에서 읽음 {Whole(s.CacheRead)}", $"{Whole(s.CacheRead)} read from cache out of {Whole(s.Prompt)} input tokens")),
    ];

    /// The models with the most tokens, `most` of them. Their shares, efforts and every figure are in their tooltips.
    public static List<TokenItem> ModelItems(TokenView v, int most) => [.. v.Models.Take(most).Select(m =>
    {
        string name = Pretty(m.Model), source = Source(m.Provider);
        return new TokenItem(TokenSplit.KindOf(m.Provider, m.Model), name, source, Priced(new(m.Cost)), m.Cost is not null, TokensOf(m.Counts), ModelTip(m, name, source));
    })];

    /// One of the sessions, by the name it has; `open`: opens the Bloom chat it is, where that is still kept.
    public static TokenItem SessionItem(TokenSession s, string name, Action? open)
    {
        var estimate = TokenEstimate.Of(s);
        return new(TokenSplit.KindOf(s.Provider, null), name, SessionTail(s), Priced(estimate), estimate.Usd is not null, TokensOf(s.Counts), SessionTip(s, name), open);
    }

    private static string TokensOf(TokenCounts counts) => Tr($"{Count(counts.Total)} 토큰", $"{Count(counts.Total)} tokens");

    public static string PeriodWord => Tr("기간", "Period");

    /// The period of a view, for its block's header; `open` shows the others under it. Since when it counts is in its tooltip.
    public static HeadChoice Period(TokenView v, Action<FrameworkElement> open)
    {
        string covers = Long(v.Period);
        return Section2.Choice(Short(v.Period), $"{PeriodWord}, {covers}", Since(v) is { } from ? covers + "\n" + from : covers, open);
    }

    /// The periods to choose from, the one shown ticked, and which that is.
    public static (List<ActionItem> List, int Now) Periods(TokenPeriod now, Action<TokenPeriod> pick) => ([.. AllPeriods.Select(p => new ActionItem
    {
        Title = Short(p),
        Glyph = p == now ? G.Check : G.Calendar,
        StayOpen = true,
        Run = () =>
        {
            if (p != now) pick(p);
        },
    })], Array.IndexOf(AllPeriods, now));
}
