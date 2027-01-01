using System;
using Bloom.App;

namespace Bloom.Ai;

internal static partial class TokenStats
{
    private static (int Version, long Hour, long LocalHour, TimeZoneInfo Zone, bool Demo, TokenLedger.Snapshot Data)? ledger;

    /// On the UI thread, from the sums already published. Only null means every AI.
    public static TokenLedger Ledger(string? kind) => Ledger(kind, out _);

    /// An empty provider needs to know whether counting has found calls anywhere, not the all-time session ranking.
    public static TokenLedger Ledger(string? kind, out bool anyCalls)
    {
        var sample = madeUp;
        if (sample is not null && sample != TokenDemo.View)
        {
            var all = sample(TokenPeriod.All);
            anyCalls = all.Sum.Calls > 0;
            return TokenLedger.FromViews(all, sample(TokenPeriod.Month), kind);
        }

        var now = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTimeFromUtc(now, zone);
        long hour = now.Ticks / TimeSpan.TicksPerHour, localHour = local.Ticks / TimeSpan.TicksPerHour;
        bool demo = sample is not null;
        // A zone change can move older days even when today's offset stays the same.
        TokenLedger.Snapshot data;
        if (ledger is { } cached && cached.Version == version && cached.Hour == hour && cached.LocalHour == localHour
            && ReferenceEquals(cached.Zone, zone) && cached.Demo == demo) data = cached.Data;
        else
        {
            data = demo ? new TokenLedger.Snapshot(local.Date, TokenDemo.LedgerDays(local))
                : TokenLedger.FromBuckets(buckets, now, zone);
            ledger = (version, hour, localHour, zone, demo, data);
        }
        anyCalls = data.HasCalls;
        return data.For(kind);
    }
}
