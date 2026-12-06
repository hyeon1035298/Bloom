using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Lab;

/// Frames of a local video: it plays in a <video> of a page, each frame is sought, presented and shot as the page shows it
/// (the viewport has the video's size, so a frame is as the video drew it, down to MaxWidth wide). A format the browser cannot
/// decode ends in an BrowserException that says so.
internal static class VideoFrameGrabber
{
    private const int MaxWidth = 1920;
    private const int MaxFrames = 300;
    private const int LoadMs = 15000, PresentMs = 400;
    private const string Host = "<!doctype html><meta charset=\"utf-8\"><body style=\"margin:0;background:#000;overflow:hidden\">";

    public static async Task<IReadOnlyList<string>> Run(BrowserPage page, string video, double fps, string outDir)
    {
        if (!File.Exists(video)) throw new FileNotFoundException("No such video.", video);
        if (!(fps > 0)) throw new ArgumentOutOfRangeException(nameof(fps), "The frame rate must be above zero.");
        Directory.CreateDirectory(outDir);
        string folder = Path.Combine(Path.GetTempPath(), "bloom-lab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string host = Path.Combine(folder, "video.html");
            File.WriteAllText(host, Host);
            await page.Navigate(BrowserUrl.Normalize(host));
            var info = await page.Evaluate(BrowserScripts.Call("video-open", BrowserUrl.Normalize(video), LoadMs));
            if (info.TryGetProperty("error", out var error))
                throw new BrowserException(Tr("브라우저가 이 영상을 열지 못했습니다.", "The browser could not open this video.") + " (" + error.GetString() + "; " + Supported(info) + ")");
            double scale = Math.Min(1, MaxWidth / Math.Max(1.0, info.GetProperty("w").GetDouble()));
            int width = Math.Max(1, (int)Math.Round(info.GetProperty("w").GetDouble() * scale)), height = Math.Max(1, (int)Math.Round(info.GetProperty("h").GetDouble() * scale));
            double duration = info.GetProperty("duration").GetDouble();
            await page.Viewport(width, height);
            await page.Evaluate($"(() => {{ const v = document.getElementById('v'); v.style.cssText = 'display:block;width:{width}px;height:{height}px'; }})()");
            int count = (int)Math.Min(MaxFrames, Math.Max(1, Math.Ceiling(duration * fps)));
            var frames = new List<string>();
            for (int i = 0; i < count; i++)
            {
                // the last frame is the one just before the end: seeking to the end itself shows nothing new
                double t = Math.Min(i / fps, Math.Max(0, duration - 0.001));
                await page.Evaluate(BrowserScripts.Call("video-seek", t, PresentMs));
                string file = Path.Combine(outDir, $"f-{i + 1:000}.png");
                await page.Screenshot(file);
                frames.Add(file);
            }
            return frames;
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("lab browser: video page", e);
            }
        }
    }

    /// What the browser said about the usual types ("probably", "maybe", "" for none), as one line.
    private static string Supported(JsonElement info) =>
        info.TryGetProperty("canPlay", out var types)
            ? string.Join(", ", types.EnumerateObject().Select(t => $"{t.Name}{(t.Value.GetString() is { Length: > 0 } s ? "=" + s : "=no")}"))
            : "";
}
