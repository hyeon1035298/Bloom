using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// translate: the translation window over a made-up screen (a dark dialog in Japanese, a light page in English), read
/// by the OCR for real: 번역 범위 테두리 and 제자리 번역's covers (and the line alone with 덮기 off), and the language list
/// open with a search typed. The translation is a fixed one given in place of the AI (TranslateWindow.QaTranslate):
/// nothing is sent, nothing of the user's plan spent. The overlay is left out of screen captures, so each picture is put
/// together from the parts as they lie on the screen. What the OCR read goes in translate.txt.
internal static partial class Captures
{
    /// Each made-up screen: its lines as drawn and their translations, matched to what the OCR read by their letters.
    private static readonly (string id, string lang, (string src, string ko)[] lines)[] TranslateSamples =
    {
        ("dark", "ja", new[]
        {
            ("設定を保存しますか？", "설정을 저장할까요?"),
            ("変更内容はまだ保存されていません。", "변경 내용이 아직 저장되지 않았습니다."),
            ("このまま閉じると、最後に保存した状態に戻ります。", "이대로 닫으면 마지막으로 저장한 상태로 돌아갑니다."),
            ("保存して閉じる", "저장하고 닫기"),
        }),
        ("light", "en", new[]
        {
            ("Why small screens need bigger type", "작은 화면에 더 큰 글자가 필요한 이유"),
            ("Most people read a phone at arm's length, so text that", "사람들은 대개 휴대폰을 팔 길이만큼 떨어뜨려 읽어서, 데스크톱에서 괜찮던"),
            ("looks fine on a desktop turns into a squint on the bus.", "글자도 버스에서는 눈을 찡그리게 됩니다."),
        }),
    };

    private static async Task TranslateScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        var s = Settings.Current;
        string wasRead = s.OcrLanguage, wasTo = s.TranslateTo;
        bool wasCover = s.TranslateCover;
        try
        {
            Theme.Apply("dark");
            s.TranslateTo = "ko";
            foreach (var (id, lang, lines) in TranslateSamples)
            {
                var (px, sw, sh) = TranslateScreen(id);
                s.OcrLanguage = lang;
                var (big, bw, bh, scale) = Ocr.ScreenGrab.ForOcr(px, sw, sh);
                // the language itself, else the PC's (Windows OCR may know English only as en-US)
                var r = await Ocr.Ocr.Recognize(big, bw, bh, lang) ?? await Ocr.Ocr.Recognize(big, bw, bh, null);
                log.AppendLine($"[{id}] read in {r?.Language ?? "(nothing)"}, scale {scale}");
                foreach (var l in r?.Lines ?? new())
                    log.AppendLine($"  @{l.X / scale:0},{l.Y / scale:0} {l.Width / scale:0}x{l.Height / scale:0} {l.Text}");
                if (r is null || r.Lines.Count == 0) continue;
                foreach (var b in Ocr.CoverBlocks.Make(r.Lines, scale, px, sw, sh))
                    log.AppendLine($"  block {b.Box} line {b.LineHeight:0.#} back {b.Back} fore {b.Fore}: {b.Source}");
                Ocr.TranslateWindow.QaTranslate = async ask =>
                {
                    await Task.Yield(); // in after the window is made, as an answer comes
                    return (QaTranslation(ask, lines), null);
                };
                foreach (bool cover in new[] { true, false })
                {
                    if (!cover && id != "dark") continue;
                    s.TranslateCover = cover;
                    var area = new Ocr.ScreenRect(-31000, -31000, sw, sh);
                    var tw = new Ocr.TranslateWindow(host, area, r.Text, true, new Ocr.OcrReading(r, px, scale)) { Left = -32000, Top = -32000, ShowActivated = false };
                    tw.Show();
                    await Task.Delay(400);
                    string name = cover ? $"translate-cover-{id}" : $"translate-border-{id}";
                    SaveTranslate(Path.Combine(dir, name + ".png"), px, sw, sh, tw, null);
                    if (cover && id == "dark")
                    {
                        // the target chip's list with 태 typed, the reading chip's as it opens
                        foreach (var (reading, query, file) in new[] { (false, En ? "tha" : "태", "translate-menu-target"), (true, "", "translate-menu-reading") })
                        {
                            var menu = tw.LanguageMenuForQa(reading, query);
                            SaveTranslate(Path.Combine(dir, file + ".png"), null, sw, sh, tw, menu);
                        }
                    }
                    tw.Close();
                    if (!cover) continue;
                    // 한 번 번역 of the same area, at the size it opens in
                    var once = new Ocr.TranslateWindow(host, area, r.Text, false, new Ocr.OcrReading(r, px, scale)) { Left = -32000, Top = -32000, ShowActivated = false };
                    once.Show();
                    await Task.Delay(400);
                    SaveTranslate(Path.Combine(dir, $"translate-once-{id}.png"), null, sw, sh, once, null);
                    once.Close();
                }
            }
        }
        catch (Exception e)
        {
            log.AppendLine(e.ToString());
        }
        finally
        {
            Ocr.TranslateWindow.QaTranslate = null;
            s.OcrLanguage = wasRead;
            s.TranslateTo = wasTo;
            s.TranslateCover = wasCover;
        }
        File.WriteAllText(Path.Combine(dir, "translate.txt"), log.ToString());
    }

    /// The fixed answer to a numbered ask: the pieces hold the lines drawn in their order (a letter the OCR misread
    /// aside), so each piece takes the next lines while their length fits its own, and gets their translations.
    private static string QaTranslation(string ask, (string src, string ko)[] lines)
    {
        int count = ask.Split('\n').Count(l => l.StartsWith("[#", StringComparison.Ordinal));
        var pieces = TranslateSegments.Split(ask, count) ?? new[] { ask };
        static int Bare(string t) => t.Count(c => !char.IsWhiteSpace(c));
        int next = 0;
        var answers = new List<string>();
        for (int i = 0; i < pieces.Length; i++)
        {
            var taken = new List<string>();
            int room = Bare(pieces[i]), used = 0;
            while (next < lines.Length && (i == pieces.Length - 1 || taken.Count == 0 || used + Bare(lines[next].src) / 2 <= room))
            {
                used += Bare(lines[next].src);
                taken.Add(lines[next++].ko);
            }
            answers.Add(taken.Count > 0 ? string.Join(" ", taken) : pieces[i]);
        }
        return count > 0 ? TranslateSegments.Join(answers) : answers[0];
    }

    /// A made-up screen as the OCR gets it (BGRA at 100 %): a dark dialog in Japanese with a blue button, or a light page
    /// in English.
    private static (byte[] px, int w, int h) TranslateScreen(string id)
    {
        bool dark = id == "dark";
        int W = 620, H = dark ? 170 : 150;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            void Text(string t, string font, double size, FontWeight weight, Color c, double x, double y) =>
                dc.DrawText(new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal), size, new SolidColorBrush(c), 1), new Point(x, y));
            var lines = TranslateSamples.First(x => x.id == id).lines;
            if (dark)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x21, 0x28)), null, new Rect(0, 0, W, H));
                Text(lines[0].src, "Yu Gothic UI", 18, FontWeights.Bold, Color.FromRgb(0xF1, 0xF1, 0xF3), 24, 20);
                Text(lines[1].src, "Yu Gothic UI", 13.5, FontWeights.Normal, Color.FromRgb(0xC9, 0xCD, 0xD6), 24, 58);
                Text(lines[2].src, "Yu Gothic UI", 13.5, FontWeights.Normal, Color.FromRgb(0xC9, 0xCD, 0xD6), 24, 80);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x3D, 0x6F, 0xE0)), null, new Rect(24, 116, 124, 34), 6, 6);
                Text(lines[3].src, "Yu Gothic UI", 13, FontWeights.Normal, Color.FromRgb(0xF3, 0xF6, 0xFB), 40, 123);
            }
            else
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF6, 0xF4, 0xEF)), null, new Rect(0, 0, W, H));
                Text(lines[0].src, "Georgia", 19, FontWeights.Bold, Color.FromRgb(0x22, 0x20, 0x1C), 28, 22);
                Text(lines[1].src, "Georgia", 14, FontWeights.Normal, Color.FromRgb(0x45, 0x42, 0x3C), 28, 64);
                Text(lines[2].src, "Georgia", 14, FontWeights.Normal, Color.FromRgb(0x45, 0x42, 0x3C), 28, 87);
            }
        }
        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var px = new byte[W * H * 4];
        rtb.CopyPixels(px, W * 4, 0);
        return (px, W, H);
    }

    /// One picture as it lies on the screen, in physical pixels: the made-up screen with the overlay on it (`px`; null:
    /// the panel alone), the panel under it, and an open language list where its chip is.
    private static void SaveTranslate(string file, byte[]? px, int sw, int sh, Ocr.TranslateWindow tw, (SmoothBorder card, Point at)? menu)
    {
        var frame = tw.FrameForQa();
        frame.UpdateLayout();
        double s = VisualTreeHelper.GetDpi(frame).DpiScaleX;
        var panel = Render(frame, s);
        const int pad = 24, gap = 8;
        var parts = new List<(BitmapSource bmp, double x, double y)>();
        double panelTop = pad;
        if (px is not null && tw.OverlayForQa is { } ov)
        {
            parts.Add((BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgra32, null, px, sw * 4), pad, pad));
            parts.Add((Render(ov.Root, VisualTreeHelper.GetDpi(ov.Root).DpiScaleX), pad - 1, pad - 1));
            panelTop = pad + sh + gap;
        }
        parts.Add((panel, pad, panelTop));
        if (menu is { } m)
        {
            var card = m.card;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            // the card's rim under the chip, a little in from its left edge; the room round it is its shadow's
            parts.Add((Render(card, s, withMargin: true), pad + (m.at.X - 6 - card.Margin.Left) * s, panelTop + (m.at.Y + 4 - card.Margin.Top) * s));
        }
        double right = parts.Max(p => p.x + p.bmp.PixelWidth) + pad, bottom = parts.Max(p => p.y + p.bmp.PixelHeight) + pad;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x84)), null, new Rect(0, 0, right, bottom));
            foreach (var (bmp, x, y) in parts) dc.DrawImage(bmp, new Rect(x, y, bmp.PixelWidth, bmp.PixelHeight));
        }
        var all = new RenderTargetBitmap((int)Math.Ceiling(right), (int)Math.Ceiling(bottom), 96, 96, PixelFormats.Pbgra32);
        all.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(all));
        using var fs = File.Create(file);
        enc.Save(fs);
    }

    /// `withMargin`: an element laid out on its own, drawn with the room round it (a menu card's shadow).
    private static BitmapSource Render(FrameworkElement el, double s, bool withMargin = false)
    {
        var size = withMargin ? el.DesiredSize : new Size(el.ActualWidth, el.ActualHeight);
        int bw = (int)Math.Round(size.Width * s), bh = (int)Math.Round(size.Height * s);
        var rtb = new RenderTargetBitmap(Math.Max(1, bw), Math.Max(1, bh), 96 * s, 96 * s, PixelFormats.Pbgra32);
        rtb.Render(el);
        return rtb;
    }
}
