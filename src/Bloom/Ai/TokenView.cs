using System;
using System.Collections.Generic;

namespace Bloom.Ai;

/// What a block shows for one period. From and To in local time. Cost: priced models only; Unpriced and UnpricedTokens:
/// the models with no price and their tokens (in Sum, not in Cost). Models: every model, most tokens first. Bars: oldest
/// first, every bar of the period, zeros too. Sum.Calls 0 = nothing counted in the period (the block shows its empty line).
/// A session view accounts for every token in Sessions, OtherSessions and NoSession. The other blocks need no ranking.
internal sealed record TokenView(TokenPeriod Period, DateTime From, DateTime To, TokenCounts Sum, double Cost, int Unpriced, long UnpricedTokens,
    IReadOnlyList<TokenModel> Models, TokenUnit Unit, IReadOnlyList<TokenBar> Bars)
{
    /// The requested rows and tooltip, most tokens first (the same tokens: by Id); [] for a summary.
    public IReadOnlyList<TokenSession> Sessions { get; init; } = [];

    /// Sessions past the tooltip. Keep only totals and the amounts in rank order, not the session objects.
    public (long Tokens, int Unpriced, double[] Costs) OtherSessions { get; init; } = (0, 0, []);

    public int SessionCount => Sessions.Count + OtherSessions.Costs.Length;

    /// The last line includes the tooltip's sessions and any rows kept for a taller view of the same period.
    public (int Count, long Tokens, double Cost, int Unpriced) RestAfter(int shown)
    {
        var rest = (Count: OtherSessions.Costs.Length, OtherSessions.Tokens, Cost: 0d, OtherSessions.Unpriced);
        for (int i = shown; i < Sessions.Count; i++)
        {
            var s = Sessions[i];
            rest.Count++;
            rest.Tokens += s.Counts.Total;
            rest.Cost += s.Cost ?? 0;
            if (s.Cost is null) rest.Unpriced++;
        }
        // Adding a subtotal first can change the last cent. Use the full list's order at any row count.
        foreach (double cost in OtherSessions.Costs) rest.Cost += cost;
        return rest;
    }

    /// What no session holds: sums folded into days (past TokenIndex.HourDays) and calls whose line named no session.
    public TokenCounts NoSession { get; init; }

    /// Nothing counted: no models, no bars.
    public static TokenView Empty(TokenPeriod period)
    {
        var now = DateTime.Now;
        return new(period, now, now, default, 0, 0, 0, [], TokenUnit.Hour, []);
    }
}
