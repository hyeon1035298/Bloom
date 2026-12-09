using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Lab;

/// A Chromium browser of this PC (Edge first, then Chrome, Brave, Chromium; BrowserLocator), driven headless over the
/// Chrome DevTools Protocol: pages drawn to pictures, sites measured, canvases checked, video cut into frames. One browser is
/// shared by the run (BrowserHost), with no window of its own.
/// Every call throws BrowserException when no browser is found or it fails, and OperationCanceledException when `ct` is cancelled.
internal static class HeadlessBrowser
{
    private const int RenderMaxMs = 30_000, RenderGraceMs = 300;
    private const int ShotSettleMs = 1500, ShotScale = 2, ShotMaxWidth = 4000, ShotMaxHeight = 8000;

    /// The browser the calls drive (its name and exe), or null when this PC has none: for messages such as "opened in Chrome".
    public static BrowserInfo? Current => BrowserLocator.Find();

    /// A browser is installed on this PC.
    public static bool Available => Current is not null;

    /// Draws the page `htmlPath` at `w`×`h` CSS pixels (a picture of w×scale by h×scale pixels) to `outPng`, once the page is
    /// done: when it sets `window.__done` to true (30 s at most), or else when its fonts are ready. `transparent` clears
    /// the default white, so a page whose body has no background is shot with an alpha channel.
    public static Task<string> RenderHtml(string htmlPath, int w, int h, double scale, string outPng, CancellationToken ct, bool transparent = false) =>
        BrowserHost.WithPage(async page =>
        {
            if (!File.Exists(htmlPath)) throw new FileNotFoundException("No such page.", htmlPath);
            await page.Viewport(w, h, scale: scale);
            if (transparent) await page.ClearBackground();
            await page.Navigate(BrowserUrl.Normalize(htmlPath));
            string state = (await page.Evaluate(BrowserScripts.Call("render-wait", RenderMaxMs, RenderGraceMs))).GetStringOrNull() ?? "";
            if (state == "timeout") throw new BrowserException(Tr("페이지가 30초 안에 그려지지 않았습니다.", "The page did not finish drawing in 30 seconds."));
            await page.Screenshot(outPng);
            return outPng;
        }, ct);

    /// A picture of the address `url` (or a local page) at `w`×`h`, or its whole length when `full` (up to 4000×8000), to `outPng`.
    public static Task<string> Shot(string url, int w, int h, bool full, string outPng, CancellationToken ct) =>
        BrowserHost.WithPage(async page =>
        {
            await page.Viewport(w, h, scale: ShotScale);
            await page.Navigate(BrowserUrl.Normalize(url));
            await page.Delay(ShotSettleMs);
            if (full)
            {
                var size = await page.Evaluate("({ w: Math.max(document.documentElement.scrollWidth, document.body.scrollWidth), h: Math.max(document.documentElement.scrollHeight, document.body.scrollHeight, document.body.firstElementChild?.getBoundingClientRect().height || 0) })");
                await page.Screenshot(outPng, new PageClip(0, 0, Math.Min(size.GetProperty("w").GetDouble(), ShotMaxWidth), Math.Min(size.GetProperty("h").GetDouble(), ShotMaxHeight)));
            }
            else await page.Screenshot(outPng);
            return outPng;
        }, ct);

    /// Measures the site at `url` into `outDir`: desktop slices, phone screens, hover states and the style digest.
    public static Task<SiteDigest> MeasureSite(string url, string outDir, CancellationToken ct) =>
        BrowserHost.WithPage(page => SiteMeasure.Run(page, url, outDir), ct);

    /// Runs the canvas gate on `indexHtml`: what to fix, what to look at, console errors, and each piece alone in `outDir`.
    public static Task<TasteCheck> Check(string indexHtml, string outDir, CancellationToken ct) =>
        BrowserHost.WithPage(page => TasteChecker.Run(page, indexHtml, outDir), ct);

    /// The frames of the video file at the moments `times` gives for its length (in seconds) into `outDir` as f-001.png,
    /// f-002.png, ..., in that order.
    public static Task<IReadOnlyList<string>> VideoFrames(string video, Func<double, IReadOnlyList<double>> times, string outDir, CancellationToken ct) =>
        BrowserHost.WithPage(page => VideoFrameGrabber.Run(page, video, times, outDir), ct);

    /// Closes the shared browser now (Bloom ends); a later call starts it again.
    public static void Stop() => BrowserHost.Stop();
}
