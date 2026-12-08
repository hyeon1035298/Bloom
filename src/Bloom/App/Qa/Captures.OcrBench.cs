using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ocr;

namespace Bloom.App;

/// `--qa-ocr <out.txt> --qa-ocr-sheet <png> <truth.json>`: the OCR sample sheet (tests\Bloom.Tests\Fixtures\ocr) read block by
/// block by Windows OCR (as Bloom reads with it: twice as large, the block's language when installed) and by RapidOCR
/// at 1, 2 and 4 threads and on the block enlarged twice; then one 2560 x 1440 screen of the Korean and English blocks,
/// as it is and shrunk to RapidOCR's own 2000 cap; memory with the models loaded and let go. Character error rate:
/// whitespace removed, edit distance over the expected length.
internal static partial class Captures
{
    private const int BenchRuns = 3;
    private static readonly int[] BenchThreads = { 1, 2, 4 };

    public static async Task OcrBench(Host host, string png, string truthFile, string file)
    {
        var log = new StringBuilder();
        try
        {
            var (sheet, sw, sh) = LoadBgra(png);
            using var truth = JsonDocument.Parse(File.ReadAllText(truthFile));
            int bw = truth.RootElement.GetProperty("w").GetInt32(), bh = truth.RootElement.GetProperty("h").GetInt32();
            var samples = truth.RootElement.GetProperty("samples").EnumerateArray().Select(s => (
                id: s.GetProperty("id").GetString()!, lang: s.GetProperty("lang").GetString()!, top: s.GetProperty("top").GetInt32(),
                text: string.Join("\n", s.GetProperty("lines").EnumerateArray().Select(l => l.GetString())))).ToList();
            // one screen: the Korean and English blocks down a 2560 x 1440 picture, each further right
            const int screenW = 2560, screenH = 1440;
            var screen = new byte[screenW * screenH * 4];
            for (int i = 0; i < screen.Length; i += 4) (screen[i], screen[i + 1], screen[i + 2], screen[i + 3]) = (240, 240, 240, 255);
            var onScreen = samples.Where(s => s.lang is "ko" or "en").ToList();
            for (int k = 0; k < onScreen.Count; k++)
            {
                int x = k * 400, y = 40 + k * 270;
                for (int row = 0; row < bh; row++) Buffer.BlockCopy(sheet, ((onScreen[k].top + row) * sw) * 4, screen, ((y + row) * screenW + x) * 4, bw * 4);
            }
            var ko = OcrLanguages.Find("ko")!;

            // memory first, before Windows' OCR is in the process: a block, the screen, a block again, each loaded and let go
            byte[] first = OcrPixels.Crop(sheet, sw, new PixelBox(0, samples[0].top, bw, samples[0].top + bh));
            log.AppendLine($"memory (2 threads), at start: {Memory()}");
            foreach (var (name, px, w, h) in new[] { ("a block", first, bw, bh), ("the screen", screen, screenW, screenH), ("a block again", first, bw, bh) })
            {
                RapidOcr.Read(px, w, h, ko);
                log.AppendLine($"  {name} read: {Memory()}");
                RapidOcr.Release();
                log.AppendLine($"  let go: {Memory()}");
            }
            await Task.Delay(3000); // the heap hands back freed pages a little later
            log.AppendLine($"  3 s later: {Memory()}");

            log.AppendLine($"\nsheet {sw}x{sh}, block {bw}x{bh}, Windows recognizers: {string.Join(", ", WinOcr.Languages())}");
            var rows = new List<string>();
            foreach (var s in samples)
            {
                byte[] block = OcrPixels.Crop(sheet, sw, new PixelBox(0, s.top, bw, s.top + bh));
                var lang = OcrLanguages.Find(s.lang)!;
                var timer = Stopwatch.StartNew();
                var win = await Ocr.Ocr.WithWindows(block, bw, bh, s.lang, true);
                double winMs = timer.Elapsed.TotalMilliseconds;
                var times = new Dictionary<int, (double ms, double det)>();
                OcrOutput? rapid = null;
                foreach (int threads in BenchThreads)
                {
                    RapidOcr.Release();
                    RapidOcr.Threads = threads;
                    RapidOcr.Read(block, bw, bh, lang); // loading is not timed
                    double best = double.MaxValue, det = 0;
                    for (int i = 0; i < BenchRuns; i++)
                    {
                        timer.Restart();
                        rapid = RapidOcr.Read(block, bw, bh, lang);
                        if (timer.Elapsed.TotalMilliseconds < best) (best, det) = (timer.Elapsed.TotalMilliseconds, RapidOcr.LastDetectionMs);
                    }
                    times[threads] = (best, det);
                }
                RapidOcr.Threads = 2;
                var (big, gw, gh, _) = ScreenGrab.Twice(block, bw, bh);
                var twice = RapidOcr.Read(big, gw, gh, lang);
                double cw = win is null ? 1 : Cer(win.Text, s.text), cr = Cer(rapid!.Text, s.text), c2 = Cer(twice.Text, s.text);
                log.AppendLine($"## {s.id} ({s.lang}, model {lang.Model})\nwant:\n{s.text}\n-- windows ({winMs:0} ms, {win?.Language}):\n{win?.Text}\n-- rapid:\n{rapid.Text}");
                foreach (var l in rapid.Lines) log.AppendLine($"   @{l.X:0},{l.Y:0} {l.Width:0}x{l.Height:0}");
                log.AppendLine($"-- rapid on 2x:\n{twice.Text}\n");
                rows.Add($"{s.id} | {cw:0.0%} | {cr:0.0%} | {c2:0.0%} | {winMs:0} | " + string.Join(" | ", BenchThreads.Select(t => $"{times[t].ms:0} ({times[t].det:0})")));
            }
            log.AppendLine("id | windows CER | rapid CER | rapid 2x CER | windows ms | " + string.Join(" | ", BenchThreads.Select(t => $"rapid ms {t}t (det)")));
            rows.ForEach(r => log.AppendLine(r));

            string want = string.Join("\n", onScreen.Select(s => s.text));
            log.AppendLine($"\nscreen {screenW}x{screenH}, {onScreen.Count} blocks, korean model, 2 threads");
            RapidOcr.Read(screen, screenW, screenH, ko);
            foreach (var (name, w, h) in new[] { ("as it is", screenW, screenH), ("shrunk to 2000 (RapidOCR's cap)", 2000, 1120) })
            {
                byte[] px = OcrPixels.Resize(screen, screenW, screenH, w, h);
                var timer = Stopwatch.StartNew();
                var r = RapidOcr.Read(px, w, h, ko);
                log.AppendLine($"{name}: {timer.Elapsed.TotalMilliseconds:0} ms (detection {RapidOcr.LastDetectionMs:0}), CER {Cer(r.Text, want):0.0%}, {r.Lines.Count} lines");
            }
            RapidOcr.Release();
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        File.WriteAllText(file, log.ToString());
        host.Quit();
    }

    /// Private bytes after a full collection, and how much of them is the GC's committed heap.
    private static string Memory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        using var p = Process.GetCurrentProcess();
        return $"private {p.PrivateMemorySize64 / 1048576.0:0} MB (GC committed {GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576.0:0})";
    }

    /// A PNG's pixels as BGRA.
    private static (byte[] px, int w, int h) LoadBgra(string png)
    {
        var frame = BitmapDecoder.Create(new Uri(Path.GetFullPath(png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var px = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return (px, bgra.PixelWidth, bgra.PixelHeight);
    }

    /// Character error rate: whitespace removed, Levenshtein distance over the expected length.
    private static double Cer(string got, string want)
    {
        string a = string.Concat(got.Where(c => !char.IsWhiteSpace(c))), b = string.Concat(want.Where(c => !char.IsWhiteSpace(c)));
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            var cur = new int[b.Length + 1];
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++) cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = cur;
        }
        return prev[b.Length] / (double)Math.Max(1, b.Length);
    }
}
