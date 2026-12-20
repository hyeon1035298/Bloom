using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// One reader per open thread. Collapse bursts of changes into one wake-up, not one HTTP request per token.
internal sealed class T3Feed : IDisposable
{
    private const int BatchLimit = 64;
    private readonly CancellationTokenSource life = new();
    private readonly Channel<byte> signal = Channel.CreateBounded<byte>(1);
    private readonly List<T3Update> pending = new();
    private readonly Task reader;
    private readonly bool settledOnly;
    private volatile bool connected;
    private bool refresh;
    private int chars;
    private int disposed;

    public bool Connected => connected;
    public static readonly TimeSpan SafetyRead = TimeSpan.FromSeconds(5);

    public T3Feed(string thread, Func<string, Action<T3Update>, CancellationToken, Task> listen, bool settledOnly = false)
    {
        this.settledOnly = settledOnly;
        var ct = life.Token;
        reader = Task.Run(async () =>
        {
            try { await listen(thread, Post, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            finally
            {
                connected = false;
                signal.Writer.TryComplete();
            }
        });
    }

    private void Post(T3Update update)
    {
        if (settledOnly && update != T3Update.Refresh) return;
        lock (pending)
        {
            if (disposed != 0) return;
            connected = true;
            if (refresh) return;
            if (update.Offset < 0 || pending.Count == BatchLimit || update.Chunk.Length > T3Chats.MaxChars - chars)
            {
                pending.Clear();
                refresh = true;
            }
            else
            {
                pending.Add(update);
                chars += update.Chunk.Length;
            }
            signal.Writer.TryWrite(0);
        }
    }

    /// null: the stream closed. An empty batch means to re-read the authoritative page.
    public async Task<T3Update[]?> Next(TimeSpan wait, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(wait);
        try
        {
            if (!await signal.Reader.WaitToReadAsync(timeout.Token).ConfigureAwait(false)) return null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return []; }
        // A burst of run and item events usually describes a single change of state.
        await Task.Delay(40, ct).ConfigureAwait(false);
        lock (pending)
        {
            signal.Reader.TryRead(out _);
            var batch = pending.ToArray();
            pending.Clear();
            chars = 0;
            refresh = false;
            return batch;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        life.Cancel();
        signal.Writer.TryComplete();
        _ = reader.ContinueWith(_ => life.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
