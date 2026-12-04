using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Bloom.Ui;

/// The order a cache's entries came in, for a cache that holds no more than `limit` of them: past it the oldest go,
/// except one asked for again since it came in, which goes to the back once instead. So what is on screen all the time
/// stays and what was seen once ages out, without a full clear that makes everything be made again. The cache keeps
/// its own entries; this keeps their keys. Seen may be called from any thread; Add only by the cache's one writer.
internal sealed class CacheAges<TKey> where TKey : notnull
{
    private readonly Queue<TKey> order = new();
    private readonly ConcurrentDictionary<TKey, byte> seen = new();
    private readonly int limit;

    public CacheAges(int limit) => this.limit = limit;

    /// The entry was asked for: it is spared once when its turn to go comes.
    public void Seen(TKey key)
    {
        if (!seen.ContainsKey(key)) seen.TryAdd(key, 0); // the lookup takes no lock: this is on every row drawn
    }

    /// A new entry came in; `drop` is told each key that goes to keep the cache within its limit.
    public void Add(TKey key, Action<TKey> drop)
    {
        order.Enqueue(key);
        // each pass clears the marks it meets, so this ends within two rounds of the queue
        for (int spared = 0; order.Count > limit;)
        {
            TKey old = order.Dequeue();
            if (spared < 2 * limit && seen.TryRemove(old, out _))
            {
                spared++;
                order.Enqueue(old);
                continue;
            }
            seen.TryRemove(old, out _);
            drop(old);
        }
    }
}
