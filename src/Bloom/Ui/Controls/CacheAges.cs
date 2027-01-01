using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Bloom.Ui;

/// The order a cache's pictures came in. Past the entry or pixel limit the oldest go,
/// except one asked for again since it came in, which goes to the back once instead. So what is on screen all the time
/// stays and what was seen once ages out, without a full clear that makes everything be made again. The cache keeps
/// its own entries; this keeps their keys. Seen may be called from any thread; Add only by the cache's one writer.
internal sealed class CacheAges<TKey> where TKey : notnull
{
    // Eight MiB of 32-bit pictures per cache: over 200 file results at 96 px or 600 emoji at 56 px.
    private const int DefaultPixels = 2 * 1024 * 1024;
    private sealed class Entry
    {
        public long Pixels;
        public volatile bool Seen;
    }

    private readonly Queue<TKey> order = new();
    private readonly ConcurrentDictionary<TKey, Entry> entries = new();
    private readonly int limit;
    private readonly long maxPixels;
    private long pixels;

    public CacheAges(int limit, long maxPixels = DefaultPixels) => (this.limit, this.maxPixels) = (limit, maxPixels);

    /// The entry was asked for: it is spared once when its turn to go comes.
    public void Seen(TKey key)
    {
        // A late hit after eviction must not add the key back. No lock on the drawing thread.
        if (entries.TryGetValue(key, out var entry)) entry.Seen = true;
    }

    /// A picture came in. Two queued requests can replace the same key; count only its latest picture.
    public void Add(TKey key, Action<TKey> drop, long size = 0)
    {
        if (!entries.TryGetValue(key, out var entry))
        {
            entries[key] = entry = new Entry();
            order.Enqueue(key);
        }
        pixels += size - entry.Pixels;
        entry.Pixels = size;
        // each pass clears the marks it meets, so this ends within two rounds of the queue
        for (int spared = 0; order.Count > limit || pixels > maxPixels;)
        {
            TKey old = order.Dequeue();
            var oldest = entries[old];
            if (spared < 2 * limit && oldest.Seen)
            {
                oldest.Seen = false;
                spared++;
                order.Enqueue(old);
                continue;
            }
            pixels -= oldest.Pixels;
            entries.TryRemove(old, out _);
            drop(old);
        }
    }
}
