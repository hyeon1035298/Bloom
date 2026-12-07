using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// One browser process running headless with its DevTools connection. It runs in a kill-on-close job (CommandJob) with no
/// window, so what it starts goes with it when it is closed here and when Bloom ends, even by a crash.
internal sealed class BrowserProcess : IDisposable
{
    private const string ProfileFolder = @"lab\browser-profile";
    private static readonly TimeSpan ReadyWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(1.5);

    // headless (the new mode, the same engine as the window), a port of its own choosing, no first-run pages, no sync or
    // extensions; scrollbars off and audio muted so a screenshot shows the page only; videos play without a click. Edge
    // hands its tabs to Windows' Alt+Tab (WindowTabManager, msWindowTabManagerPublic) even headless, and the entries of
    // the pages it drew stayed in Alt+Tab with no window behind them: that is turned off (Chrome ignores the name)
    private static readonly string[] Flags =
    [
        "--headless=new", "--remote-debugging-port=0", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
        "--disable-sync", "--hide-scrollbars", "--mute-audio", "--autoplay-policy=no-user-gesture-required",
        "--disable-features=msWindowTabManagerPublic",
    ];

    private readonly ChildProcess process;
    private readonly CommandJob job;
    private int disposed;

    private BrowserProcess(ChildProcess process, CommandJob job, CdpConnection cdp)
    {
        this.process = process;
        this.job = job;
        Cdp = cdp;
    }

    public CdpConnection Cdp { get; }

    /// Still running and connected.
    public bool Alive => !process.HasExited && !Cdp.Closed.IsCompleted;

    /// Starts the browser and connects once it has written its port. The process is ended again when that fails.
    public static async Task<BrowserProcess> Start(CancellationToken ct)
    {
        var info = BrowserLocator.Find() ?? throw new BrowserException(Tr("Edge나 Chrome 같은 브라우저를 찾을 수 없습니다.", "Could not find Edge, Chrome or a similar browser."));
        string profile = Paths.InLocal(ProfileFolder);
        Directory.CreateDirectory(profile);
        string portFile = Path.Combine(profile, "DevToolsActivePort");
        try
        {
            File.Delete(portFile); // the last run's: it names a port nobody listens on
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab browser: port file", e);
        }
        var job = CommandJob.Create() ?? throw new BrowserException(Tr("브라우저를 시작하지 못했습니다.", "Could not start the browser.") + " (job)");
        ChildProcess? child = null;
        try
        {
            string line = McpLaunch.CommandLine(info.Path, string.Join(' ', Flags) + " " + McpLaunch.Quote("--user-data-dir=" + profile) + " about:blank");
            child = ChildProcess.Start(line, null, ApiCommand.Environment().Kept, job);
            // nobody reads the browser's output: drained so a full pipe never stops it
            _ = child.Output.CopyToAsync(Stream.Null, CancellationToken.None);
            _ = child.Error.CopyToAsync(Stream.Null, CancellationToken.None);
            var (port, path) = await WaitForPort(portFile, child, ct).ConfigureAwait(false);
            var cdp = await CdpConnection.Connect(new Uri($"ws://127.0.0.1:{port}{path}"), ct).ConfigureAwait(false);
            return new BrowserProcess(child, job, cdp);
        }
        catch
        {
            child?.Kill();
            job.Kill();
            if (child is not null) Release(child);
            job.Dispose();
            throw;
        }
    }

    private static async Task<(int Port, string Path)> WaitForPort(string portFile, ChildProcess child, CancellationToken ct)
    {
        var until = DateTime.UtcNow + ReadyWait;
        while (DateTime.UtcNow < until)
        {
            if (child.HasExited) throw new BrowserException(Tr("브라우저가 준비되기 전에 끝났습니다.", "The browser closed before it was ready.") + " (" + child.ExitCode + ")");
            if (ReadPort(portFile) is { } found) return found;
            await Task.Delay(PollEvery, ct).ConfigureAwait(false);
        }
        throw new BrowserException(Tr("브라우저가 시간 안에 준비되지 않았습니다.", "The browser was not ready in time."));
    }

    private static (int Port, string Path)? ReadPort(string portFile)
    {
        try
        {
            return File.Exists(portFile) ? DevToolsActivePort.Parse(File.ReadAllText(portFile)) : null;
        }
        catch (IOException)
        {
            return null; // the browser is still writing it
        }
    }

    /// Asks the browser to close (it writes its profile), then ends whatever is left of it.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            using var limit = new CancellationTokenSource(CloseWait);
            if (Alive) _ = Cdp.Send("Browser.close", null, null, limit.Token).Wait(CloseWait);
        }
        catch (Exception e) when (e is AggregateException or OperationCanceledException or BrowserException)
        {
            // it did not close by itself: ended below
        }
        Cdp.Dispose();
        process.WaitForExit((int)CloseWait.TotalMilliseconds);
        job.Kill();
        Release(process);
        job.Dispose();
    }

    /// The process handle and the three pipes (the process object closes only its handle).
    private static void Release(ChildProcess child)
    {
        child.Input.Dispose();
        child.Output.Dispose();
        child.Error.Dispose();
        child.Dispose();
    }
}
