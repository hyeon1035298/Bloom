using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ocr.GoogleLens;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-lens <dir> <png>…`: each picture translated into Korean for real, by Google Lens and by the AI, in the 한 번 번역
/// window over a made-up screen (the area off-screen), timed, with a picture of the covers each way; Lens's paragraphs
/// as it answered them (lens-<name>.txt, to hold against chrome-lens-py's). For the first picture also a refusal (Lens at
/// an address that refuses), which has to fall back to the AI, and the pictures of the live panel's one row and of the
/// question before the first use. Sends the pictures to Google and spends the user's AI plan: run only on sample
/// pictures, with a scratch --data.
internal static partial class Captures
{
    /// How long one translation may take before the run gives up on it.
    private static readonly TimeSpan LensQaLimit = TimeSpan.FromSeconds(120);

    public static async Task LensQa(Host host, string dir, string[] pngs)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        var s = Settings.Current;
        string wasWay = s.TranslateWay, wasTo = s.TranslateTo, wasRead = s.OcrLanguage;
        bool wasConsent = s.LensConsent, wasCover = s.TranslateCover;
        try
        {
            s.TranslateTo = Lang.Code == "en" ? "en" : "ko"; // Bloom's language (--lang): the 바뀐 점 pictures of both
            s.OcrLanguage = "auto";
            s.LensConsent = true;
            s.TranslateCover = true;
            for (int i = 0; i < pngs.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(pngs[i]);
                var (px, w, h) = LoadBgra(pngs[i]);

                // Lens itself: the paragraphs as they came
                var sw = Stopwatch.StartNew();
                var r = await LensClient.Read(px, w, h, "", "auto", s.TranslateTo, default);
                log.AppendLine($"[{name}] {w}x{h} lens direct {sw.ElapsedMilliseconds} ms, {r.Paragraphs.Count} paragraphs, {r.Paragraphs.Count(p => p.Translation is not null)} translated, language {r.Language}");
                var dump = new StringBuilder();
                foreach (var p in r.Paragraphs)
                {
                    dump.AppendLine("# " + string.Join(" / ", p.Lines));
                    dump.AppendLine("> " + (p.Translation ?? "(none)").Replace("\n", " / ", StringComparison.Ordinal));
                    foreach (var b in p.Boxes) dump.AppendLine($"  box {b.CenterX:0.0000},{b.CenterY:0.0000} {b.Width:0.0000}x{b.Height:0.0000} turn {b.Rotation:0.###}");
                    dump.AppendLine($"  fore {p.TextColor:X8} back {p.BackColor:X8}");
                }
                File.WriteAllText(Path.Combine(dir, $"lens-{name}.txt"), dump.ToString());

                foreach (var (way, label) in new[] { ("lens", "lens"), ("ai", "ai") }.Concat(i == 0 ? new[] { ("lens", "fallback") } : []))
                {
                    s.TranslateWay = way;
                    LensClient.AddressForQa = label == "fallback" ? LensClient.Address.Replace("/v1/crupload", "/v1/refused-for-qa", StringComparison.Ordinal) : null;
                    log.AppendLine($"[{name}] {label}: {await Once(host, px, w, h, Path.Combine(dir, $"{label}-{name}.png"))}");
                    LensClient.AddressForQa = null;
                }
            }

            // the live panel's one row, both ways (no screen read: the QA answer stands in for the AI)
            Ocr.TranslateWindow.QaTranslate = _ => Task.FromResult<(string?, string?)>((null, null));
            foreach (string way in new[] { "lens", "ai" })
            {
                s.TranslateWay = way;
                var tw = new Ocr.TranslateWindow(host, new Ocr.ScreenRect(-31000, -31000, 900, 300), null, true) { Left = -32000, Top = -32000, ShowActivated = false };
                tw.Show();
                await Task.Delay(400);
                await tw.Dispatcher.InvokeAsync(() => Shots.Save(tw.FrameForQa(), Path.Combine(dir, $"live-{way}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                log.AppendLine($"live {way}: {tw.ActualWidth:0}x{tw.ActualHeight:0}, status {tw.StatusForQa}");
                tw.Close();
            }
            Ocr.TranslateWindow.QaTranslate = null;

            var cw = LensConsent.ForQa();
            cw.WindowStartupLocation = WindowStartupLocation.Manual;
            cw.Left = cw.Top = -32000;
            cw.ShowActivated = false;
            cw.Show();
            await Task.Delay(300);
            await cw.Dispatcher.InvokeAsync(() => Shots.Save((FrameworkElement)cw.Content, Path.Combine(dir, "consent.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            cw.Close();
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        finally
        {
            LensClient.AddressForQa = null;
            Ocr.TranslateWindow.QaTranslate = null;
            s.TranslateWay = wasWay;
            s.TranslateTo = wasTo;
            s.OcrLanguage = wasRead;
            s.LensConsent = wasConsent;
            s.TranslateCover = wasCover;
        }
        File.WriteAllText(Path.Combine(dir, "lens.txt"), log.ToString());
        host.Quit();
    }

    /// One 한 번 번역 of the picture the way that is set, timed from the window's making to its last answer; its picture
    /// saved. → how long, and what the status line and the covers' translations say.
    private static async Task<string> Once(Host host, byte[] px, int w, int h, string file)
    {
        var sw = Stopwatch.StartNew();
        var area = new Ocr.ScreenRect(-31000, -31000, w, h);
        var tw = new Ocr.TranslateWindow(host, area, null, false, picture: px) { Left = -32000, Top = -32000, Width = Math.Clamp(w, 340, 620), ShowActivated = false };
        tw.Show();
        string result;
        if (tw.OnceForQa is { } once && await Task.WhenAny(once, Task.Delay(LensQaLimit)) == once)
        {
            long ms = sw.ElapsedMilliseconds;
            await Task.Delay(300);
            SaveTranslate(file, px, w, h, tw, null);
            int covers = tw.KnownForQa.Split("\n-- panel\n")[0].Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            result = $"{ms} ms, {covers} translations, status: {tw.StatusForQa}";
            // the wheel turned over the area, as WheelWatch reports it: the covers fade out at once (both ways alike)
            tw.WheelForQa(new Native.Win32.POINT { X = area.X + w / 2, Y = area.Y + h / 2 }, 120);
            await Task.Delay(250);
            SaveTranslate(Path.ChangeExtension(file, null) + "-wheel.png", px, w, h, tw, null);
            result += $", wheel: covers {(tw.OverlayForQa?.CoversOpacityForQa ?? -1):0.##} opacity";
        }
        else result = "no answer in " + LensQaLimit.TotalSeconds + " s";
        tw.Close();
        return result;
    }
}
