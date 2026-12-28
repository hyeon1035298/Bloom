using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Bloom.App;

/// Asks the PC for one kind of thing, one after another and off the UI thread. Its thread is there only while something of
/// the kind is wanted or still has to be done: a monitor can take a write long after the screen that asked for it is gone,
/// and a screen opened meanwhile goes on behind that write on the same thread. With `atOnce` there is no thread, and
/// nothing is asked twice: for a PC that answers without delay.
internal sealed class PcWorker(string name, bool atOnce)
{
    private sealed class Poll(PcHold hold, Action<PcHold> read, int everyMs, long due)
    {
        public PcHold Hold { get; } = hold;
        public Action<PcHold> Read { get; } = read;
        public int EveryMs { get; } = everyMs;
        public long Due = due;
    }

    private readonly object gate = new();
    private readonly Queue<Action> jobs = new();
    private readonly List<Poll> polls = []; // the worker's thread alone
    private int wanted;
    private Thread? thread;

    /// Whether anything of it runs.
    public bool Runs
    {
        get
        {
            lock (gate) return thread is not null;
        }
    }

    /// Something of its kind is wanted: the thread stays until as many Release have come.
    public void Hold()
    {
        lock (gate) wanted++;
    }

    public void Release()
    {
        lock (gate)
        {
            wanted--;
            Monitor.Pulse(gate);
        }
    }

    public void Do(Action job)
    {
        if (atOnce)
        {
            Run(job);
            return;
        }
        lock (gate)
        {
            jobs.Enqueue(job);
            if (thread is null)
            {
                thread = new Thread(Work) { IsBackground = true, Name = "Bloom PC " + name };
                thread.Start();
            }
            Monitor.Pulse(gate);
        }
    }

    /// Reads again every `everyMs`, for what Windows does not announce; first after `firstMs`. Within a job of this worker.
    public void Every(PcHold hold, Action<PcHold> read, int everyMs, int? firstMs = null)
    {
        if (!atOnce) polls.Add(new Poll(hold, read, everyMs, Environment.TickCount64 + (firstMs ?? everyMs)));
    }

    /// Within a job of this worker.
    public void Stop(PcHold hold) => polls.RemoveAll(p => p.Hold == hold);

    private void Work()
    {
        while (true)
        {
            Action? job;
            Poll? due = null;
            lock (gate)
            {
                while (!jobs.TryDequeue(out job))
                {
                    if (wanted == 0)
                    {
                        thread = null;
                        return;
                    }
                    due = polls.MinBy(p => p.Due);
                    long wait = due is null ? Timeout.Infinite : due.Due - Environment.TickCount64;
                    if (due is not null && wait <= 0) break;
                    Monitor.Wait(gate, (int)wait);
                }
            }
            if (job is not null)
            {
                Run(job);
                continue;
            }
            due!.Due = Environment.TickCount64 + due.EveryMs;
            if (!due.Hold.Ended) Run(() => due.Read(due.Hold));
        }
    }

    /// Windows' services come and go, and each has errors of its own: one that fails takes nothing else with it.
    private void Run(Action job)
    {
        try
        {
            job();
        }
        catch (Exception e)
        {
            Core.Log.Error("PC " + name, e);
        }
    }
}
