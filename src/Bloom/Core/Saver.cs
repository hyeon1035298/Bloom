using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Bloom.Core;

/// Debounces snapshots and serializes their commits. UI-owned data is captured on its dispatcher;
/// debounced file IO stays on a worker, and a stale queued snapshot cannot overwrite a newer explicit flush.
/// A write that reports failure stays pending and is tried again later, waiting longer each time.
internal sealed class Saver : IDisposable
{
    private const int FirstRetryMs = 1000, LastRetryMs = 30_000;

    private readonly object stateGate = new();
    private readonly object writeGate = new();
    private readonly Func<Func<bool>> prepare; // the snapshot; the write it hands back says whether it was written
    private readonly Dispatcher? owner;
    private readonly Timer timer;
    private readonly int delay;
    private long revision, due;
    private bool pending, disposed;
    private int failures; // writes failed in a row

    internal bool Pending { get { lock (stateGate) return pending; } }

    /// For stores that already synchronize access to their data: an exception leaves the write pending.
    public Saver(Action save, int delayMs = 400) : this(() => Done(save), null, delayMs) { }

    /// For stores that already synchronize access to their data (clipboard, query memory, app names): `save` says
    /// whether the file was written, and a write that was not stays pending and is tried again.
    public Saver(Func<bool> save, int delayMs = 400) : this(() => save, null, delayMs) { }

    private Saver(Func<Func<bool>> prepare, Dispatcher? owner, int delayMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(delayMs);
        this.prepare = prepare;
        this.owner = owner;
        delay = delayMs;
        timer = new Timer(_ => Elapsed(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// Call while loading the store on its owning UI thread. Only the immutable JSON goes to a worker.
    public static Saver ForJson<T>(string file, Func<T> value, int delayMs = 400) => new(() =>
    {
        try
        {
            byte[] snapshot = JsonSerializer.SerializeToUtf8Bytes(value(), Json.Options);
            return () => Json.TrySaveBytes(file, snapshot) || Json.IsBlocked(file); // a blocked file waits for a new Load, not a retry
        }
        catch (Exception e)
        {
            Json.WriteFailed(file, e);
            return static () => false;
        }
    }, Dispatcher.CurrentDispatcher, delayMs);

    /// For data a UI holds itself (a document's text): `prepare` runs on this thread's dispatcher and takes the snapshot,
    /// the write it hands back runs on a worker (on the caller's thread for Flush).
    public static Saver ForUi(Func<Action> prepare, int delayMs) => new(() => Done(prepare()), Dispatcher.CurrentDispatcher, delayMs);

    /// A write that reports nothing succeeds when it returns.
    private static Func<bool> Done(Action write) => () =>
    {
        write();
        return true;
    };

    public void Touch()
    {
        lock (stateGate)
        {
            if (disposed) return;
            revision++;
            pending = true;
            due = Environment.TickCount64 + delay;
            timer.Change(delay, Timeout.Infinite);
        }
    }

    private void Elapsed()
    {
        long version;
        lock (stateGate)
        {
            if (disposed || !pending) return;
            long remaining = due - Environment.TickCount64;
            if (remaining > 0)
            {
                timer.Change((int)Math.Min(remaining, int.MaxValue), Timeout.Infinite);
                return;
            }
            version = revision;
        }
        if (owner is null) Capture(version, background: false);
        else if (!owner.HasShutdownStarted) owner.BeginInvoke(DispatcherPriority.Background, () => Capture(version, background: true));
    }

    /// Explicit flush also saves values changed without Touch, as export/shutdown callers expect.
    public void Flush()
    {
        long version;
        lock (stateGate)
        {
            if (disposed) return;
            version = ++revision;
            pending = true;
            timer.Change(Timeout.Infinite, Timeout.Infinite);
        }
        if (owner is not null && !owner.CheckAccess()) owner.Invoke(() => Capture(version, background: false));
        else Capture(version, background: false);
    }

    private void Capture(long version, bool background)
    {
        try
        {
            Func<bool> commit;
            lock (stateGate)
            {
                if (disposed || !pending || version != revision) return;
                commit = prepare();
            }
            if (background) _ = Task.Run(() => Write(version, commit));
            else Write(version, commit);
        }
        catch (Exception e)
        {
            Log.Error("saver snapshot", e);
            lock (stateGate) Settle(version, written: false);
        }
    }

    private void Write(long version, Func<bool> commit)
    {
        lock (writeGate)
        {
            lock (stateGate)
                if (disposed || !pending || version != revision) return;
            bool written = false;
            try
            {
                written = commit();
            }
            catch (Exception e)
            {
                Log.Error("saver", e);
            }
            finally
            {
                lock (stateGate) Settle(version, written);
            }
        }
    }

    /// Under stateGate. A newer Touch or Flush has its own write coming; otherwise a written snapshot is done and one
    /// that failed stays pending for another try (the write itself logs why, once per run of failures).
    private void Settle(long version, bool written)
    {
        if (written) failures = 0;
        if (version != revision) return;
        if (written)
        {
            pending = false;
            return;
        }
        int wait = (int)Math.Min(LastRetryMs, (long)FirstRetryMs << Math.Min(failures, 5));
        failures++;
        due = Environment.TickCount64 + wait;
        if (!disposed) timer.Change(wait, Timeout.Infinite);
    }

    /// Cancel queued work and finish an active commit before a store is reloaded/replaced.
    public void Dispose()
    {
        lock (stateGate)
        {
            disposed = true;
            pending = false;
            revision++;
            timer.Dispose();
        }
        lock (writeGate) { }
    }
}
