using System;

namespace Bloom.Ai;

/// One bar: its start in local time, the sums in it and their cost (priced models only).
/// A zero cost alone cannot distinguish a free rate from a missing rate. Keep the call count
/// for bars where calls were recorded without any tokens.
internal readonly record struct TokenBar(DateTime Start, TokenCounts Counts, double Cost)
{
    public long UnpricedTokens { get; init; } = -1;
    public long UnpricedCalls { get; init; } = -1;

    /// Whose tokens they are.
    public TokenSplit ByAi { get; init; }
}
