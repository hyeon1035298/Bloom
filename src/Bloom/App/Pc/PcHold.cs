using System;
using System.Collections.Generic;

namespace Bloom.App;

/// One thing PcState keeps up, from the first screen that wants it to the last that lets go. The next first one gets
/// another: what still comes for an ended one is late and counts no more.
internal sealed class PcHold(PcWant want)
{
    private readonly HashSet<Action<PcHold>> asked = [];
    private readonly List<IDisposable> watches = [];
    private volatile bool ended;

    public PcWant Want { get; } = want;

    /// The screens that want it. The UI thread's.
    public int Count { get; set; }

    public bool Ended => ended;

    /// The UI thread, as the last screen lets go; its worker follows with LetGo.
    public void End() => ended = true;

    /// Whether `read` has to be put in the queue: one that waits there reads the newest too.
    public bool Ask(Action<PcHold> read)
    {
        lock (asked) return !ended && asked.Add(read);
    }

    public void Begin(Action<PcHold> read)
    {
        lock (asked) asked.Remove(read);
    }

    /// Windows' news, closed with it; without them it is still read. The worker's.
    public void Keep(Func<IDisposable?> open)
    {
        try
        {
            if (open() is { } watch) watches.Add(watch);
        }
        catch (Exception e)
        {
            Core.Log.Error($"PC news of {Want}", e);
        }
    }

    /// The worker's.
    public void LetGo()
    {
        foreach (var watch in watches) watch.Dispose();
        watches.Clear();
    }
}
