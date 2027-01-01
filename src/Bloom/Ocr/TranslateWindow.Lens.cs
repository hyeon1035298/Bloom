using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ocr.GoogleLens;

namespace Bloom.Ocr;

/// 번역 방식: AI (the OCR reads the area, the AI translates its text) or Google 렌즈 (the area's picture goes to Google
/// Lens, which reads and translates it in one call and says where each paragraph is). Chosen from the model menu,
/// kept in Settings.TranslateWay; Google 렌즈 only with an area and once its risks are agreed to (LensConsent). A reading
/// Lens can't make (no answer, a refusal) is made the AI way, and the status line says so; the next one tries Lens again.
internal sealed partial class TranslateWindow
{
    private const string WayAi = "ai", WayLens = "lens";

    /// Live: readings that found the area changed again, at most, before it is sent anyway; doubled after each such
    /// send up to LensLongestWait (an area that never holds still is not sent every few seconds for as long as it is
    /// open), back to LensMostWaits once a reading finds it still.
    private const int LensMostWaits = 3, LensLongestWait = 24;

    private int lensCalls;
    private int lensWaits; // live: readings since the area changed that found it changed again
    private int lensPatience = LensMostWaits; // live: lensWaits that send it anyway
    private bool fellBack; // the last reading was meant for Google Lens and made by the AI
    private bool lensWaiting; // live: the area changed; sent to Lens once a reading finds it still
    private string? lensTarget; // 번역할 언어 자동: the target the last Lens reading's text called for

    /// 번역 방식 is Google 렌즈 (used where there is an area to send).
    internal static bool LensWay => Settings.Current.TranslateWay == WayLens && Settings.Current.LensConsent;

    private bool UseLens => !area.IsEmpty && LensWay;

    private static string WayName(bool lens) => lens ? Tr("Google 렌즈", "Google Lens") : "AI";

    /// The way chip: AI ↔ Google 렌즈, asking first the first time Google 렌즈 is picked. The area is then read the new
    /// way (live at once; 한 번 번역 the picture it read).
    private void ToggleWay()
    {
        bool lens = !UseLens;
        if (lens && !LensConsent.Ask(this)) return;
        Settings.Current.TranslateWay = lens ? WayLens : WayAi;
        Settings.Save();
        fellBack = false;
        Chrome();
        Afresh();
    }

    /// Everything shown translated again from the area: live with the next reading at once, 한 번 번역 from the picture it
    /// read (the screen as it is now when it has none).
    private void Afresh()
    {
        CancelReading();
        Forget();
        if (live)
        {
            lastPixels = null;
            settleNow = true;
            _ = Read();
        }
        else if (readPixels is { } px) _ = Once((byte[])px.Clone());
        else _ = ReadAgain();
    }

    /// 한 번 번역 of the area's pixels (`px`, the area's size): by Google Lens when that is the way and it answers, else the
    /// OCR's reading of them translated by the AI.
    private async Task Once(byte[] px)
    {
        int gen = readGen;
        try
        {
            if (UseLens && await ByLens(px)) return;
            if (Stale(gen)) return;
            Status(Tr("화면을 읽는 중…", "Reading screen…"));
            var (big, w, h, scale) = await Task.Run(() => ScreenGrab.ForOcr(px, area.Width, area.Height));
            if (Stale(gen)) return;
            var r = await Ocr.Recognize(big, w, h, host.OcrLanguage());
            if (Stale(gen)) return;
            if (r is null || r.Text.Trim().Length == 0)
            {
                text = "";
                Failed(Tr("인식된 글자 없음", "No text recognized"));
                Status(Tr("인식된 글자 없음", "No text recognized"));
                return;
            }
            readIn = r.Language;
            var blocks = await Task.Run(() => CoverBlocks.Make(r.Lines, scale, px, area.Width, area.Height));
            if (Stale(gen)) return;
            Have(blocks, px);
            await Translate(r.Text.Trim(), blocks);
        }
        catch (Exception e)
        {
            Log.Error("translate once", e);
            if (!Stale(gen)) Failed(e.Message);
        }
    }

    /// Live, Google 렌즈: a change takes the covers over it off and waits; a reading that finds the area as it was then
    /// sends it (one call for each still screen, as the AI way sends a block once two readings find it). An area that
    /// never holds still (a video, an animation behind the text) is sent after LensMostWaits readings. When Lens can't
    /// make it, the OCR reads the same pixels and the blocks not yet translated go to the AI.
    private async Task LiveLens(string sig, byte[] pixels, ScreenRect rect, int gen)
    {
        bool still = true;
        if (sig != lastPixels)
        {
            lastPixels = sig;
            bool hit = await TakeOffChanged(pixels, rect);
            if (Stale(gen)) return;
            lensWaiting = true;
            // only a change under the covers counts toward sending it anyway: one beside them (a clock, a video) waits
            // for the area to hold still
            if (!settleNow && (!hit || ++lensWaits < lensPatience)) return;
            still = settleNow;
        }
        if (!lensWaiting && !settleNow) return;
        lensWaiting = settleNow = false;
        lensWaits = 0;
        lensPatience = still ? LensMostWaits : Math.Min(lensPatience * 2, LensLongestWait);
        var px = pixels.AsSpan(0, rect.Width * rect.Height * 4).ToArray(); // the grab's array is filled again by the next reading
        if (await ByLens(px) || Stale(gen)) return;
        var (big, w, h, _) = await Task.Run(() => ScreenGrab.ForOcr(px, rect.Width, rect.Height));
        if (Stale(gen)) return;
        var r = await Ocr.Recognize(big, w, h, host.OcrLanguage());
        if (Stale(gen)) return;
        if (r is null)
        {
            Status(); // not left saying Google Lens is at work
            return;
        }
        readIn = r.Language;
        var blocks = await Task.Run(() => CoverBlocks.Make(r.Lines, (double)w / rect.Width, px, rect.Width, rect.Height));
        if (Stale(gen)) return;
        Have(blocks, px);
        var send = blocks.Where(b => !known.ContainsKey(Normalize(b.Source)) && !asked.Contains(Normalize(b.Source))).ToList();
        if (send.Count > 0) await Translate(string.Join("\n", send.Select(b => b.Source)), send);
        else Status();
    }

    /// The area's pixels (`px`, the area's size) read and translated by Google Lens; its paragraphs become the blocks the
    /// covers lie on. False when Lens could not be used (logged, and the status line will say the AI made it).
    private async Task<bool> ByLens(byte[] px)
    {
        if (closed || paused) return true;
        int gen = readGen;
        running?.Cancel();
        using var cts = running = new CancellationTokenSource();
        try
        {
            work.Working = true;
            Status(Tr("Google 렌즈로 번역 중…", "Translating with Google Lens…"));
            var s = Settings.Current;
            string reading = OcrLanguages.Find(s.OcrLanguage) is { } l ? LensClient.Code(l.Tag) : "";
            string source = reading.Length > 0 ? reading : "auto";
            string target = s.TranslateTo != OcrLanguages.Auto ? s.TranslateTo : lensTarget ?? Translator.TargetFor("", OcrLanguages.Auto);
            lensCalls++;
            var r = await LensClient.Read(px, area.Width, area.Height, reading, source, LensClient.Code(target), cts.Token);
            if (cts.IsCancellationRequested || Stale(gen)) return true;
            if (s.TranslateTo == OcrLanguages.Auto)
            {
                // 자동: the text read decides the target, as for the AI; Lens asked again when the guess before it was wrong
                string want = Translator.TargetFor(string.Join("\n", r.Paragraphs.SelectMany(p => p.Lines)), OcrLanguages.Auto);
                lensTarget = want;
                if (want != target && r.Paragraphs.Count > 0)
                {
                    lensCalls++;
                    r = await LensClient.Read(px, area.Width, area.Height, reading, source, LensClient.Code(want), cts.Token);
                    if (cts.IsCancellationRequested || Stale(gen)) return true;
                }
            }
            var found = await Task.Run(() => LensBlocks.Make(r, px, area.Width, area.Height));
            if (cts.IsCancellationRequested || Stale(gen)) return true;
            readIn = r.Language;
            fellBack = false;
            Lensed(found, px);
            return true;
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            // (a cancel in the answer's reading can come as an answer cut short)
            return true; // closed, or another reading took over
        }
        catch (Exception e)
        {
            // no answer, a refusal, or one it can't make sense of: the AI makes this reading
            if (e is LensException) Log.Write("lens: " + e.Message);
            else Log.Error("lens", e);
            fellBack = true;
            return false;
        }
        finally
        {
            if (ReferenceEquals(running, cts))
            {
                running = null;
                work.Working = false;
            }
        }
    }

    /// Lens's blocks and translations are what the covers show now, and what the panel shows (한 번 번역).
    private void Lensed(List<(CoverBlock block, string? translation)> found, byte[] px)
    {
        ClearFailure();
        var blocks = found.Select(f => f.block).ToList();
        foreach (var (block, translation) in found)
            if (translation is not null) known[Normalize(block.Source)] = translation;
        text = string.Join("\n", blocks.Select(b => b.Source));
        textBlocks = blocks;
        source.Text = Hangul.KeepAll(text);
        output.Text = Hangul.KeepAll(string.Join("\n", found.Select(f => f.translation).OfType<string>()));
        Have(blocks, px);
        if (!live) Watch();
        if (found.Count == 0) Failed(Tr("인식된 글자 없음", "No text recognized"));
        Status(found.Count == 0 ? Tr("인식된 글자 없음", "No text recognized") : null);
    }

    /// The covers over pixels that changed since the last reading come off at once (the others stay). → whether the
    /// change was under a cover (true too when there is no reading yet to tell).
    private async Task<bool> TakeOffChanged(byte[] pixels, ScreenRect rect)
    {
        int gen = readGen;
        if (readBlocks is not { } was || readPixels is not { } old) return true;
        var hit = await Task.Run(() => CoverBlocks.Touched(was, old, pixels, rect.Width, rect.Height));
        if (Stale(gen) || !ReferenceEquals(was, readBlocks)) return true;
        if (!touched.IsSupersetOf(hit))
        {
            // drawn again only when a cover comes off: every cover is made and fitted anew (a clock beside them changes
            // the area every reading)
            touched.UnionWith(hit);
            Covers();
        }
        return was.Count == 0 || hit.Count > 0;
    }

    /// The status line's first parts: what translates and how often it was asked, that Lens could not before it.
    private List<string> WhoAndCalls()
    {
        if (UseLens && !fellBack)
            return AtComma(lensCalls == 1 ? Tr("Google 렌즈, 호출 1회", "Google Lens, 1 call") : Tr($"Google 렌즈, 호출 {lensCalls}회", $"Google Lens, {lensCalls} calls"));
        string who = Translator.Who(Translator.Provider());
        string counted = calls == 1 ? Tr($"{who}, 호출 1회", $"{who}, 1 call") : Tr($"{who}, 호출 {calls}회", $"{who}, {calls} calls");
        return fellBack && UseLens ? [Tr("Google 렌즈를 쓸 수 없어 AI로 번역했습니다", "Google Lens unavailable, translated with AI"), ", " + counted] : AtComma(counted);
    }

    /// Who translates and how often, parted at the comma whatever the language writes for one: a panel too narrow for both
    /// leaves the count out.
    private static List<string> AtComma(string line) => line.IndexOfAny([',', '、', '，']) is > 0 and var at ? [line[..at], line[at..]] : [line];
}
