using System;

namespace Bloom.Board.Core;

/// A hybrid logical clock: `(utcMs << 16) | counter`, never going back on this peer and always past every stamp it
/// has seen from others, so the order of two stamps follows cause and effect even when the PCs' clocks disagree.
internal sealed class Hlc
{
    public const long MaxMillis = (1L << 46) - 1;
    public const long MaxValue = (MaxMillis << 16) | 0xFFFFL;
    public const long DefaultMaxDriftMs = 5L * 60 * 1000;

    private readonly object gate = new();
    private readonly Func<long> wallMs;
    private long last;

    /// `utcMs` is the wall clock in Unix milliseconds (the tests pass a fake one).
    public Hlc(Func<long>? utcMs = null)
    {
        wallMs = utcMs ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    /// The last stamp this clock gave or took in.
    public long Last
    {
        get
        {
            lock (gate) return last;
        }
    }

    /// A new stamp for a change made here: the wall clock when it is ahead, else one past the last stamp (saturating at MaxValue).
    public long Next()
    {
        lock (gate)
        {
            long wall = Pack(wallMs(), 0);
            long next = last < MaxValue ? last + 1 : MaxValue;
            last = Math.Max(wall, next);
            return last;
        }
    }

    /// Takes in a stamp from another peer, so this clock's next stamp comes after it without wrapping on overflow.
    public long Receive(long remote)
    {
        lock (gate)
        {
            long wall = Pack(wallMs(), 0);
            long clamped = Math.Clamp(remote, 0, MaxValue);
            long ahead = Math.Max(last, clamped);
            long next = ahead < MaxValue ? ahead + 1 : MaxValue;
            last = Math.Max(wall, next);
            return last;
        }
    }

    /// Checks that an external op stamp sits within signed HLC range and bounded future wall drift.
    public static bool IsWithinFutureDrift(long hlc, long nowMs, long maxDriftMs = DefaultMaxDriftMs) =>
        hlc >= 0 && hlc <= MaxValue && Millis(hlc) <= nowMs + maxDriftMs;

    /// A stamp from wall time and counter. A counter past 0xFFFF carries into the milliseconds, saturated at MaxMillis.
    public static long Pack(long utcMs, int counter)
    {
        long ms = Math.Max(0, utcMs);
        int c = Math.Max(0, counter);
        long carry = c >> 16;
        if (ms > MaxMillis - carry) return MaxValue;
        long totalMs = ms + carry;
        if (totalMs > MaxMillis) return MaxValue;
        return (totalMs << 16) | (uint)(c & 0xFFFF);
    }

    /// A Unix time in milliseconds as a board's file gives it; 0 for one no stamp could carry (a file from elsewhere may
    /// hold any number, and a date cannot be made from every one).
    public static long KnownMillis(long utcMs) => utcMs is >= 0 and <= MaxMillis ? utcMs : 0;

    /// The wall time a stamp carries, in Unix milliseconds.
    public static long Millis(long hlc) => hlc >> 16;

    /// The counter a stamp carries.
    public static int Counter(long hlc) => (int)(hlc & 0xFFFF);

    /// The last-writer-wins order: by stamp, then by actor id (ordinal), the same on every peer.
    public static int Compare(long hlcA, string? actorA, long hlcB, string? actorB)
    {
        int byStamp = hlcA.CompareTo(hlcB);
        return byStamp != 0 ? byStamp : string.CompareOrdinal(actorA, actorB);
    }
}
