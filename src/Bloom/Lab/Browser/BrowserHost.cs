using System;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// The one headless browser of this Bloom run: started when a job first needs it, shared by the jobs that run together (each in a tab
/// of its own), closed when none has used it for IdleClose and when Bloom ends (Stop).
internal static class BrowserHost
{
    private static readonly TimeSpan IdleClose = TimeSpan.FromMinutes(2);

    private static readonly object State = new();
    private static readonly SemaphoreSlim Starting = new(1, 1);
    private static readonly Timer Idle = new(_ => CloseIdle(), null, Timeout.Infinite, Timeout.Infinite);
    private static BrowserProcess? browser;
    private static int active;

    /// Runs `work` on a blank tab of the shared browser (started now when it is not running) and closes the tab after.
    public static async Task<T> WithPage<T>(Func<BrowserPage, Task<T>> work, CancellationToken ct)
    {
        var browser = await Acquire(ct).ConfigureAwait(false);
        try
        {
            await using var page = await BrowserPage.Open(browser, ct).ConfigureAwait(false);
            return await work(page).ConfigureAwait(false);
        }
        finally
        {
            Release();
        }
    }

    /// The running browser with this job counted on it; one that has died is replaced.
    private static async Task<BrowserProcess> Acquire(CancellationToken ct)
    {
        while (true)
        {
            if (Take() is { } running) return running;
            await Starting.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (Take() is { } started) return started;
                BrowserProcess? dead;
                lock (State)
                {
                    dead = browser;
                    browser = null;
                }
                dead?.Dispose();
                var fresh = await BrowserProcess.Start(ct).ConfigureAwait(false);
                lock (State) browser = fresh;
            }
            finally
            {
                Starting.Release();
            }
        }
    }

    private static BrowserProcess? Take()
    {
        lock (State)
        {
            if (browser is not { Alive: true } running) return null;
            active++;
            Idle.Change(Timeout.Infinite, Timeout.Infinite);
            return running;
        }
    }

    private static void Release()
    {
        lock (State)
        {
            if (--active == 0) Idle.Change(IdleClose, Timeout.InfiniteTimeSpan);
        }
    }

    private static void CloseIdle()
    {
        BrowserProcess? idle;
        lock (State)
        {
            if (active > 0) return;
            idle = browser;
            browser = null;
        }
        Close(idle);
    }

    /// Bloom is ending: the browser is closed whether a job is running on it or not.
    public static void Stop()
    {
        BrowserProcess? running;
        lock (State)
        {
            running = browser;
            browser = null;
            Idle.Change(Timeout.Infinite, Timeout.Infinite);
        }
        Close(running);
    }

    private static void Close(BrowserProcess? browser)
    {
        try
        {
            browser?.Dispose();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            Log.Error("lab browser: close", e);
        }
    }
}
