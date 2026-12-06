using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// A region of the page in CSS pixels, for a screenshot.
internal readonly record struct PageClip(double X, double Y, double Width, double Height);

/// One tab of the shared browser: opened blank, closed when disposed. It notes what the page reports (script errors, error
/// and warning lines of its console) while it is open.
internal sealed class BrowserPage : IAsyncDisposable
{
    private const string MobileAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1";
    private const string DesktopAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const int ConsoleLineMax = 300;
    private static readonly TimeSpan LoadWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(3);

    private sealed record Capture(string Format, bool CaptureBeyondViewport, Clip? Clip);

    private sealed record Clip(double X, double Y, double Width, double Height, double Scale);

    private readonly BrowserProcess browser;
    private readonly string targetId;
    private readonly string session;
    private readonly CancellationToken ct;
    private readonly object gate = new();
    private readonly List<string> errors = [];
    private readonly List<TaskCompletionSource> loadWaiters = [];

    private BrowserPage(BrowserProcess browser, string targetId, string session, CancellationToken ct)
    {
        this.browser = browser;
        this.targetId = targetId;
        this.session = session;
        this.ct = ct;
        browser.Cdp.Event += OnEvent;
    }

    /// What the page reported so far: script errors, console errors and warnings.
    public IReadOnlyList<string> Errors
    {
        get
        {
            lock (gate) return errors.ToList();
        }
    }

    /// A new blank tab. Every call on it stops when `ct` is cancelled.
    public static async Task<BrowserPage> Open(BrowserProcess browser, CancellationToken ct)
    {
        var created = await browser.Cdp.Send("Target.createTarget", new { url = "about:blank" }, null, ct).ConfigureAwait(false);
        string targetId = created.GetProperty("targetId").GetString()!;
        BrowserPage? page = null;
        try
        {
            var attached = await browser.Cdp.Send("Target.attachToTarget", new { targetId, flatten = true }, null, ct).ConfigureAwait(false);
            page = new BrowserPage(browser, targetId, attached.GetProperty("sessionId").GetString()!, ct);
            await page.Send("Page.enable");
            await page.Send("Runtime.enable");
            return page;
        }
        catch
        {
            if (page is not null) await page.DisposeAsync().ConfigureAwait(false);
            else await CloseTarget(browser, targetId).ConfigureAwait(false);
            throw;
        }
    }

    public Task<JsonElement> Send(string method, object? args = null) => browser.Cdp.Send(method, args, session, ct);

    public Task Delay(int milliseconds) => Task.Delay(milliseconds, ct);

    /// Opens `url` and waits for its load event (30 s at most: a page that never finishes loading is still captured).
    public async Task Navigate(string url)
    {
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate) loadWaiters.Add(loaded);
        var result = await Send("Page.navigate", new { url }).ConfigureAwait(false);
        if (result.TryGetProperty("errorText", out var failed) && failed.GetString() is { Length: > 0 } text)
            throw new BrowserException(Tr("페이지를 열지 못했습니다.", "The page could not be opened.") + " (" + text + ")");
        await Task.WhenAny(loaded.Task, Task.Delay(LoadWait, ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
    }

    /// Runs `expression` in the page (waiting for a promise it returns) and gives back its value; a JSON `undefined` when it
    /// has none. A script that throws becomes an BrowserException.
    public async Task<JsonElement> Evaluate(string expression)
    {
        var result = await Send("Runtime.evaluate", new { expression, returnByValue = true, awaitPromise = true }).ConfigureAwait(false);
        if (result.TryGetProperty("exceptionDetails", out var details))
        {
            string text = details.TryGetProperty("exception", out var exception) && exception.TryGetProperty("description", out var description)
                ? description.GetString() ?? ""
                : details.TryGetProperty("text", out var t) ? t.GetString() ?? "" : details.GetRawText();
            throw new BrowserException(text);
        }
        return result.TryGetProperty("result", out var value) && value.TryGetProperty("value", out var v) ? v : default;
    }

    /// The viewport (and the user agent a phone or a Mac would send) the page lays out for.
    public async Task Viewport(int width, int height, bool mobile = false, double scale = 1)
    {
        await Send("Emulation.setDeviceMetricsOverride", new { width, height, deviceScaleFactor = scale, mobile }).ConfigureAwait(false);
        await Send("Emulation.setTouchEmulationEnabled", new { enabled = mobile }).ConfigureAwait(false);
        await Send("Emulation.setUserAgentOverride", new { userAgent = mobile ? MobileAgent : DesktopAgent }).ConfigureAwait(false);
    }

    /// The page's own background becomes clear instead of white, so a body without a background shoots as transparent.
    public Task ClearBackground() =>
        Send("Emulation.setDefaultBackgroundColorOverride", new { color = new { r = 0, g = 0, b = 0, a = 0 } });

    /// Writes a PNG of the viewport, or of `clip` (which may lie beyond it) at `scale`, to `file`.
    public async Task Screenshot(string file, PageClip? clip = null, double scale = 1)
    {
        var args = new Capture("png", clip is not null, clip is { } c ? new Clip(c.X, c.Y, c.Width, c.Height, scale) : null);
        var result = await Send("Page.captureScreenshot", args).ConfigureAwait(false);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        AtomicFile.WriteBytes(file, Convert.FromBase64String(result.GetProperty("data").GetString()!), durable: false);
    }

    public Task MoveMouse(double x, double y) => Send("Input.dispatchMouseEvent", new { type = "mouseMoved", x, y });

    private void OnEvent(CdpEvent e)
    {
        if (e.SessionId != session) return;
        switch (e.Method)
        {
            case "Page.loadEventFired":
                lock (gate)
                {
                    foreach (var waiter in loadWaiters) waiter.TrySetResult();
                    loadWaiters.Clear();
                }
                break;
            case "Runtime.exceptionThrown":
                Note(ExceptionLine(e.Params));
                break;
            case "Runtime.consoleAPICalled" when e.Params.TryGetProperty("type", out var type) && type.GetString() is "error" or "warning":
                Note(ConsoleLine(e.Params));
                break;
        }
    }

    private void Note(string line)
    {
        lock (gate) errors.Add(line);
    }

    private static string ExceptionLine(JsonElement p)
    {
        if (!p.TryGetProperty("exceptionDetails", out var d)) return "";
        string text = d.TryGetProperty("exception", out var x) && x.TryGetProperty("description", out var description)
            ? description.GetString() ?? ""
            : d.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        int end = text.IndexOf('\n');
        return end < 0 ? text : text[..end];
    }

    private static string ConsoleLine(JsonElement p)
    {
        if (!p.TryGetProperty("args", out var args)) return "";
        string line = string.Join(' ', args.EnumerateArray().Select(a =>
            a.TryGetProperty("value", out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText())
            : a.TryGetProperty("description", out var d) ? d.GetString() : ""));
        return line.Length > ConsoleLineMax ? line[..ConsoleLineMax] : line;
    }

    public async ValueTask DisposeAsync()
    {
        browser.Cdp.Event -= OnEvent;
        await CloseTarget(browser, targetId).ConfigureAwait(false);
    }

    /// Closes the tab; a browser that is gone already has nothing to close.
    private static async Task CloseTarget(BrowserProcess browser, string targetId)
    {
        try
        {
            using var limit = new CancellationTokenSource(CloseWait);
            await browser.Cdp.Send("Target.closeTarget", new { targetId }, null, limit.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is BrowserException or OperationCanceledException or ObjectDisposedException)
        {
            // the tab or the whole browser is gone
        }
    }
}
