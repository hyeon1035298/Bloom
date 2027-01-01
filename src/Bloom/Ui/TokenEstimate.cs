using System.Collections.Generic;
using Bloom.Ai;

namespace Bloom.Ui;

/// A known zero, a subtotal and an unavailable estimate can all have the same numeric sum.
internal readonly record struct TokenEstimate(double? Usd, bool Partial = false, bool Idle = false)
{
    public static TokenEstimate Of(TokenView view) => view.Sum.Total > 0
        ? Of(view.Sum.Total, view.Cost, view.UnpricedTokens)
        : Of(view.Models.Count, view.Cost, view.Unpriced);

    public static TokenEstimate Of(TokenDay day) => Of(day.Tokens, day.Cost, day.Unpriced);

    public static TokenEstimate Of(TokenSession session) => session.Cost is not { } usd ? default
        : session.Counts.Total == 0 ? new(usd) : Of(session.Counts.Total, usd, session.UnpricedTokens);

    public static TokenEstimate Of(TokenBar bar) => bar.Counts.Total > 0
        ? Of(bar.Counts.Total, bar.Cost, bar.UnpricedTokens)
        : Of(bar.Counts.Calls, bar.Cost, bar.UnpricedCalls);

    private static TokenEstimate Of(long total, double usd, long unpriced)
    {
        if (total == 0) return new(0, Idle: true);
        if (unpriced == 0) return new(usd);
        // A QA source without an exact split (-1) can only prove a priced portion by a positive amount.
        return (unpriced < 0 ? usd > 0 : unpriced < total) ? new(usd, Partial: true) : default;
    }

    public static TokenEstimate Of(IReadOnlyList<TokenDay> days)
    {
        double? usd = null;
        bool missing = false;
        foreach (var day in days)
        {
            var part = Of(day);
            if (part.Idle) continue;
            if (part.Usd is { } amount) usd = (usd ?? 0) + amount;
            missing |= part.Partial || part.Usd is null;
        }
        // Empty days cost nothing, but cannot supply a rate for an unpriced day.
        return usd is not null ? new(usd, missing) : missing ? default : new(0, Idle: true);
    }

    public string Compact => !Idle && Usd is { } amount ? TokenViews.Money(amount, true) + (Partial ? "*" : "") : "—";

    public string? Note => Idle ? Tr("기록 없음", "No logs")
        : Usd is null ? Tr("가격 정보 없음", "Price unavailable")
        : Partial ? Tr("가격 있는 모델만 포함", "Priced models only") : null;

    public string Tip(bool apiRates = false)
    {
        if (Idle || Usd is not { } amount) return Note!;
        string value = TokenViews.Money(amount, false);
        string line = apiRates ? Tr($"API 가격으로 환산 {value}", $"Estimated at API rates: {value}") : Tr($"환산액 {value}", $"Est. {value}");
        return Partial ? line + "\n" + Note : line;
    }
}
