using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;

namespace Bloom.Lab;

/// The measure step: a URL goes through the headless browser's site measuring, a picture is the picture itself, a video
/// is cut into a handful of frames. Only some of what a site's measuring makes is attached (the AI reads the digest for
/// numbers; the pictures show the look).
internal static class TasteMeasure
{
    private const int DesktopMax = 3, PhoneMax = 1, HoverPairsMax = 1, VideoFramesMax = 6;
    private const double VideoFps = 1;

    public static async Task<TasteEvidence> Run(TasteSource source, string input, string dir, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);
        return source switch
        {
            TasteSource.Url => await Site(input, dir, ct),
            TasteSource.Picture => Picture(input),
            _ => await Video(input, dir, ct),
        };
    }

    private static async Task<TasteEvidence> Site(string url, string dir, CancellationToken ct)
    {
        var digest = await HeadlessBrowser.MeasureSite(url, dir, ct);
        var images = new List<string>();
        var notes = new List<string>();
        foreach (string file in digest.Desktop.Take(DesktopMax))
        {
            images.Add(file);
            notes.Add($"desktop, 1440 px wide, screen {images.Count} of {digest.Desktop.Count} (the page is {digest.PageHeight} px tall)");
        }
        foreach (string file in digest.Phone.Take(PhoneMax))
        {
            images.Add(file);
            notes.Add("phone, 390 px wide, first screen");
        }
        foreach (var hover in digest.Hovers.Take(HoverPairsMax))
        {
            images.Add(hover.Rest);
            notes.Add($"first-screen action \"{hover.Label}\" at rest");
            images.Add(hover.Hover);
            notes.Add($"the same action hovered (transition: {(hover.Transition.Length > 0 ? hover.Transition : "none")})");
        }
        return new TasteEvidence(digest.Url, images, notes, digest.Text + (digest.Consent is { Length: > 0 } c ? $"\n(a consent banner was dealt with: {c})" : ""));
    }

    private static TasteEvidence Picture(string file)
    {
        if (Chats.ImageType(file) is null) throw new TasteException(Tr("PNG, JPG, GIF, WebP 이미지만 쓸 수 있습니다.", "Only PNG, JPG, GIF and WebP pictures can be used."));
        return new TasteEvidence(Path.GetFileName(file), [file], ["the source picture itself"], "");
    }

    private static async Task<TasteEvidence> Video(string file, string dir, CancellationToken ct)
    {
        double length = 0;
        IReadOnlyList<double> times = [];
        var frames = await HeadlessBrowser.VideoFrames(file, d => times = FrameTimes(length = d), Path.Combine(dir, "frames"), ct);
        var notes = times.Take(frames.Count).Select(t => $"frame at about {t:0.#} s of {length:0.#} s").ToList();
        return new TasteEvidence(Path.GetFileName(file), frames, notes, "");
    }

    /// The moments (in seconds) the frames of a video `length` seconds long are taken at: up to VideoFramesMax of its
    /// seconds, spread evenly from the start to the end.
    public static IReadOnlyList<double> FrameTimes(double length) =>
        Spread((int)Math.Max(1, Math.Ceiling(length * VideoFps)), VideoFramesMax).Select(i => i / VideoFps).ToList();

    /// Up to `max` indexes spread evenly over `count` items, first and last included, ascending.
    public static IReadOnlyList<int> Spread(int count, int max)
    {
        if (count <= 0 || max <= 0) return [];
        if (count <= max) return Enumerable.Range(0, count).ToList();
        if (max == 1) return [0];
        return Enumerable.Range(0, max).Select(i => (int)Math.Round(i * (count - 1.0) / (max - 1))).Distinct().ToList();
    }
}
