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

/// `--qa-ocr <out.txt> --qa-ocr-sheet <png> <truth.json>`: RapidOCR through the OCR reader process, as Bloom reads with
/// it. First the reader's life (before Windows' OCR is in this process): three times a block (the first reading starts
/// the reader), the block again warm, a 2560 x 1440 screen of the Korean and English blocks cold and warm, then the
/// reader let go, with Bloom's private bytes and the reader's each time and whether onnxruntime.dll ever came into
/// Bloom; a reader killed in the middle of a reading. Then each block of the sample sheet (tests\Bloom.Tests\Fixtures\ocr)
/// read by Windows OCR (as Bloom reads with it: twice as large, the block's language when installed) and RapidOCR (and
/// on the block enlarged twice), and the screen as it is and shrunk to RapidOCR's own 2000 cap. Character error rate:
/// whitespace removed, edit distance over the expected length.
internal static partial class Captures
{
    private const int BenchRuns = 5;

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
            string want = string.Join("\n", onScreen.Select(s => s.text));
            var ko = OcrLanguages.Find("ko")!;
            byte[] first = OcrPixels.Crop(sheet, sw, new PixelBox(0, samples[0].top, bw, samples[0].top + bh));

            log.AppendLine($"Bloom at start: {Memory()}");
            for (int cycle = 1; cycle <= 3; cycle++)
            {
                var t = Stopwatch.StartNew();
                var r = await OcrReaderProcess.Read(first, bw, bh, ko);
                double firstMs = t.Elapsed.TotalMilliseconds;
                double warm = await Best(() => OcrReaderProcess.Read(first, bw, bh, ko));
                t.Restart();
                await OcrReaderProcess.Read(screen, screenW, screenH, ko);
                double screenCold = t.Elapsed.TotalMilliseconds;
                t.Restart();
                await OcrReaderProcess.Read(screen, screenW, screenH, ko);
                double screenWarm = t.Elapsed.TotalMilliseconds;
                var reader = OcrReaderProcess.Current!;
                reader.Refresh();
                log.AppendLine($"cycle {cycle}: first block {firstMs:0} ms (start + load, CER {Cer(r.Text, samples[0].text):0.0%}), warm block {warm:0} ms, screen cold {screenCold:0} ms, warm {screenWarm:0} ms");
                log.AppendLine($"  Bloom while it runs: {Memory()}; reader private {reader.PrivateMemorySize64 / 1048576.0:0} MB, peak working set {reader.PeakWorkingSet64 / 1048576.0:0} MB");
                OcrReaderProcess.Stop();
                await Task.Delay(3000);
                log.AppendLine($"  reader let go, Bloom 3 s later: {Memory()}");
            }
            using (var self = Process.GetCurrentProcess())
                log.AppendLine("onnxruntime.dll in Bloom: " + (self.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals("onnxruntime.dll", StringComparison.OrdinalIgnoreCase)) ? "YES" : "no"));

            // the reader killed while it reads a screen: that reading fails at once, the next starts a new reader
            await OcrReaderProcess.Read(first, bw, bh, ko);
            var killed = Stopwatch.StartNew();
            var reading = OcrReaderProcess.Read(screen, screenW, screenH, ko);
            await Task.Delay(150);
            OcrReaderProcess.Current?.Kill();
            string outcome;
            try
            {
                await reading;
                outcome = "read anyway";
            }
            catch (Exception e)
            {
                outcome = e.GetType().Name;
            }
            log.AppendLine($"killed mid-read: {outcome} after {killed.Elapsed.TotalMilliseconds:0} ms");
            killed.Restart();
            var again = await OcrReaderProcess.Read(first, bw, bh, ko);
            log.AppendLine($"next reading: {killed.Elapsed.TotalMilliseconds:0} ms (a new reader), CER {Cer(again.Text, samples[0].text):0.0%}, gave up: {OcrReaderProcess.GaveUp}");

            log.AppendLine($"\nsheet {sw}x{sh}, block {bw}x{bh}, Windows recognizers: {string.Join(", ", WinOcr.Languages())}");
            var rows = new List<string>();
            foreach (var s in samples)
            {
                byte[] block = OcrPixels.Crop(sheet, sw, new PixelBox(0, s.top, bw, s.top + bh));
                var lang = OcrLanguages.Find(s.lang)!;
                var timer = Stopwatch.StartNew();
                var win = await Ocr.Ocr.WithWindows(block, bw, bh, s.lang, true);
                double winMs = timer.Elapsed.TotalMilliseconds;
                var rapid = await OcrReaderProcess.Read(block, bw, bh, lang); // a new model loads: not timed
                double ms = await Best(() => OcrReaderProcess.Read(block, bw, bh, lang));
                var (big, gw, gh, _) = ScreenGrab.Twice(block, bw, bh);
                var twice = await OcrReaderProcess.Read(big, gw, gh, lang);
                double cw = win is null ? 1 : Cer(win.Text, s.text), cr = Cer(rapid.Text, s.text), c2 = Cer(twice.Text, s.text);
                log.AppendLine($"## {s.id} ({s.lang}, model {lang.Model})\nwant:\n{s.text}\n-- windows ({winMs:0} ms, {win?.Language}):\n{win?.Text}\n-- rapid:\n{rapid.Text}");
                foreach (var l in rapid.Lines) log.AppendLine($"   @{l.X:0},{l.Y:0} {l.Width:0}x{l.Height:0}");
                log.AppendLine($"-- rapid on 2x:\n{twice.Text}\n");
                rows.Add($"{s.id} | {cw:0.0%} | {cr:0.0%} | {c2:0.0%} | {winMs:0} | {ms:0}");
            }
            log.AppendLine("id | windows CER | rapid CER | rapid 2x CER | windows ms | rapid ms");
            rows.ForEach(r => log.AppendLine(r));

            log.AppendLine($"\nscreen {screenW}x{screenH}, {onScreen.Count} blocks, korean model");
            foreach (var (name, w, h) in new[] { ("as it is", screenW, screenH), ("shrunk to 2000 (RapidOCR's cap)", 2000, 1120) })
            {
                byte[] px = OcrPixels.Resize(screen, screenW, screenH, w, h);
                var timer = Stopwatch.StartNew();
                var r = await OcrReaderProcess.Read(px, w, h, ko);
                log.AppendLine($"{name}: {timer.Elapsed.TotalMilliseconds:0} ms, CER {Cer(r.Text, want):0.0%}, {r.Lines.Count} lines");
            }
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        OcrReaderProcess.Stop();
        File.WriteAllText(file, log.ToString());
        host.Quit();
    }

    /// The best of BenchRuns timings of a reading (ms).
    private static async Task<double> Best(Func<Task<OcrOutput>> read)
    {
        double best = double.MaxValue;
        for (int i = 0; i < BenchRuns; i++)
        {
            var t = Stopwatch.StartNew();
            await read();
            best = Math.Min(best, t.Elapsed.TotalMilliseconds);
        }
        return best;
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
