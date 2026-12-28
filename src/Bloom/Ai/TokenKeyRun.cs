using System;
using System.Collections.Generic;

namespace Bloom.Ai;

/// A first count can add many more keys than fit in a single checkpoint. Once saved, their
/// hours don't change. Keep them as packed pairs like the base, without a growing hash table.
internal sealed class TokenKeyRun
{
    public const int Minimum = 12 << 10;
    private const int MergeWith = 3; // previous runs, plus the incoming batch
    private const int PrefixBits = 12;
    private readonly int[] starts = new int[(1 << PrefixBits) + 1];
    public TokenCatalog.Entry[] Keys { get; }

    public static void Pack(List<TokenKeyRun> runs, Dictionary<ulong, int> keys)
    {
        // Collapse a full group of comparable runs into one allocation, including
        // any higher group it fills. Never retain more than a few runs of each size.
        int first = runs.Count, size = keys.Count;
        while (first >= MergeWith)
        {
            long previous = 0;
            for (int i = first - MergeWith; i < first; i++) previous += runs[i].Keys.Length;
            if (previous > 2L * MergeWith * size) break; // don't recopy a large run for a small batch
            size = checked((int)(size + previous));
            first -= MergeWith;
        }
        var batch = new TokenKeyRun(runs, first, keys, size);
        runs.RemoveRange(first, runs.Count - first);
        runs.Add(batch);
    }

    private TokenKeyRun(List<TokenKeyRun> runs, int first, Dictionary<ulong, int> keys, int size)
    {
        // Count each prefix, then fill its slice from the end. This leaves the offsets
        // needed by Seen and only a handful of pairs to sort together in most slices.
        Keys = GC.AllocateUninitializedArray<TokenCatalog.Entry>(size);
        foreach (ulong key in keys.Keys) starts[Prefix(key)]++;
        for (int i = first; i < runs.Count; i++)
            foreach (var pair in runs[i].Keys) starts[Prefix(pair.Key)]++;
        for (int i = 1; i < starts.Length; i++) starts[i] += starts[i - 1];
        foreach (var (key, hour) in keys) Keys[--starts[Prefix(key)]] = new(key, hour);
        for (int i = first; i < runs.Count; i++)
            foreach (var pair in runs[i].Keys) Keys[--starts[Prefix(pair.Key)]] = pair;
        for (int i = 1; i < starts.Length; i++)
        {
            int length = starts[i] - starts[i - 1];
            if (length > 1) Keys.AsSpan(starts[i - 1], length).Sort(static (a, b) => a.Key.CompareTo(b.Key));
        }
    }

    private static int Prefix(ulong key) => (int)(key >> (64 - PrefixBits));

    public bool Seen(ulong key, int keepFrom)
    {
        int at = Prefix(key);
        return TokenCatalog.Seen(Keys.AsSpan(starts[at], starts[at + 1] - starts[at]), key, keepFrom);
    }
}
