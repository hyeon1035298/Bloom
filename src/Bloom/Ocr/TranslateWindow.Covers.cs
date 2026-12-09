using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.Ocr;

/// 제자리 번역 and 번역 범위 테두리: the overlay over the area (TranslateOverlay), the blocks a reading's lines make
/// (CoverBlocks), and when their covers show. A translation's pieces come back block by block (TranslateSegments) and
/// are kept by the block's text, so a block gets its cover wherever a reading finds that text again (the page scrolled,
/// the same words came back). A cover shows while 덮기 (D) is on and the pixels it lies on are the ones its block was read
/// from: a change there takes it off until a reading puts it back, and a change anywhere else in the area (a clock, a
/// hover, an animation) leaves it as it is. A pause takes them all off, as nothing watches the screen then; 한 번 번역
/// reads the area once, so a cover it takes off stays off until the pixels under it are back as they were.
internal sealed partial class TranslateWindow
{
    /// QA: answers in place of the AI, given what would be sent (no call made, nothing of the user's plan spent); while
    /// set, live translation reads no screen either. Null in a real run.
    internal static Func<string, Task<(string? text, string? error)>>? QaTranslate;

    private TranslateOverlay? overlay;
    private IReadOnlyList<CoverBlock>? readBlocks; // the blocks on the screen: the last reading's
    private byte[]? readPixels; // the area's pixels they were read from (a copy, Width × Height × 4)
    private readonly HashSet<int> touched = new(); // readBlocks whose pixels changed since: no cover until read again
    private IReadOnlyList<CoverBlock>? textBlocks; // the blocks of what is shown translated (sent again by 다시 번역)
    private readonly Dictionary<string, string> known = new(); // a block's text (Normalize) → its translation in this target
    private readonly HashSet<string> asked = new(); // block texts already sent in this target: never sent again on their own
    private readonly HashSet<string> retried = new(); // asked texts whose translation didn't come back, let go once

    /// Sent blocks whose translation didn't come back (the call failed, or its piece was lost): asked again by the next
    /// reading, once each, so a block the model keeps dropping doesn't cost a call every reading.
    private void Unask(IEnumerable<CoverBlock> sent)
    {
        foreach (var b in sent)
            if (Normalize(b.Source) is var s && !known.ContainsKey(s) && retried.Add(s)) asked.Remove(s);
    }

    /// The area with its line (live) and its covers, shown before the panel so the panel stays above it.
    private void ShowOverlay()
    {
        if (area.IsEmpty) return;
        overlay = new TranslateOverlay(area, border: live);
        overlay.Show();
        Covers();
        wheel = OnWheel;
        WatchCovers();
        Closed += (_, _) =>
        {
            if (coverWatched) WheelWatch.Remove(wheel);
        };
    }

    private bool coverWatched; // OnWheel is among WheelWatch's listeners: 덮기 is on (always, live)

    /// The wheel (and in 한 번 번역 the area, Watch) watched only while 덮기 is on: with it off no cover lies over the text,
    /// and every mouse move would wake the UI thread for nothing. On again, the area is looked at at once, as it may have
    /// changed unseen meanwhile.
    private void WatchCovers()
    {
        if (wheel is null || CoverOn == coverWatched) return;
        coverWatched = CoverOn;
        if (!coverWatched)
        {
            WheelWatch.Remove(wheel);
            watch?.Stop();
            return;
        }
        WheelWatch.Add(wheel);
        if (watch is null) return; // no translation back yet: Watch starts it
        Unseen(); // no cover until a look finds its pixels as they were read
        watch.Start();
        _ = Look();
    }

    // the wheel turned over the area: the page under the covers is scrolling, and what it shows has to be seen to be
    // placed, so they fade out at once; once the wheel has rested WheelRestMs the covers whose pixels are as they were
    // come back, the others with a reading that finds their text again
    private const int WheelHide = 120; // a notch (a touchpad's small turns add up to it)
    private const int WheelRestMs = 350;
    private Action<Native.Win32.POINT, int>? wheel;
    private int wheelTurn, wheelGen;
    private bool wheeling;
    private DateTime wheelAt;
    private DispatcherTimer? wheelRest;

    private void OnWheel(Native.Win32.POINT at, int turn)
    {
        if (overlay is null || at.X < area.X || at.Y < area.Y || at.X >= area.X + area.Width || at.Y >= area.Y + area.Height) return;
        var now = DateTime.UtcNow;
        if ((now - wheelAt).TotalMilliseconds > WheelRestMs) wheelTurn = 0;
        wheelAt = now;
        wheelTurn += turn;
        if (!wheeling && wheelTurn < WheelHide) return;
        wheeling = true;
        wheelGen++;
        overlay.FadeCovers(false);
        if (wheelRest is null)
        {
            wheelRest = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(WheelRestMs) };
            wheelRest.Tick += async (_, _) =>
            {
                wheelRest.Stop();
                await AfterWheel();
            };
        }
        wheelRest.Stop();
        wheelRest.Start();
    }

    /// The wheel rested: the covers over pixels that changed since they were read stay off, the rest come back.
    private async Task AfterWheel()
    {
        if (closed) return; // the wheel rested after the window closed: the screen isn't read
        int gen = wheelGen;
        if (readBlocks is { } blocks && readPixels is { } was)
        {
            ScreenRect rect = area;
            var hit = await Task.Run(() => ScreenGrab.Grab(rect) is { } now ? CoverBlocks.Touched(blocks, was, now, rect.Width, rect.Height) : null);
            if (gen != wheelGen) return; // turned again meanwhile
            if (ReferenceEquals(blocks, readBlocks)) touched.UnionWith(hit ?? Enumerable.Range(0, blocks.Count).ToHashSet());
        }
        wheeling = false;
        Covers();
    }

    /// The reading Bloom Lens made (한 번 번역): its blocks from the area's pixels it was read from.
    private void Take(OcrReading first)
    {
        readIn = first.Ocr.Language;
        if (area.IsEmpty || first.Pixels.Length < area.Width * area.Height * 4) return;
        Have(CoverBlocks.Make(first.Ocr.Lines, first.Scale, first.Pixels, area.Width, area.Height), first.Pixels);
    }

    /// A reading's blocks and the pixels they were read from (copied: the array a live reading grabs into is filled
    /// again by the next one) are what the covers lie on now.
    private void Have(IReadOnlyList<CoverBlock> blocks, byte[] pixels)
    {
        int n = area.Width * area.Height * 4;
        if (readPixels?.Length != n) readPixels = new byte[n];
        Array.Copy(pixels, readPixels, n);
        readBlocks = blocks;
        touched.Clear();
        Covers();
    }

    /// A translation of `blocks` came back in `pieces` (null ones didn't come back whole): each kept by its block's text.
    private void Learned(IReadOnlyList<CoverBlock>? blocks, string?[]? pieces)
    {
        if (blocks is null || pieces is null) return;
        for (int i = 0; i < blocks.Count && i < pieces.Length; i++)
            if (pieces[i] is { } p) known[Normalize(blocks[i].Source)] = p;
        Covers();
        if (!live) Watch();
    }

    /// The translations so far are of another target, engine or thinking level: none shown or kept.
    private void Forget()
    {
        known.Clear();
        asked.Clear();
        retried.Clear();
        Covers();
    }

    /// Blocks of the reading that are new to this target: sent once, with the rest of `blocks` (one call, every piece
    /// in it, so each cover's words are of one translation).
    private bool Unasked(IReadOnlyList<CoverBlock> blocks) =>
        blocks.Any(b => Normalize(b.Source) is { Length: >= 2 } s && !known.ContainsKey(s) && !asked.Contains(s));

    // 한 번 번역 reads the area once: while its covers are up, the area's pixels are compared every LiveSeconds with the
    // ones it read (no OCR, no call), and a cover whose pixels differ comes off until they are back
    private DispatcherTimer? watch;
    private byte[]? watchPixels;
    private bool looking;

    private void Watch()
    {
        if (closed) return; // an answer that came after the window closed: nothing to watch for
        if (watch is null)
        {
            watch = new DispatcherTimer { Interval = tick.Interval };
            watch.Tick += async (_, _) => await Look();
            Closed += (_, _) => watch.Stop();
        }
        if (CoverOn) watch.Start(); // 덮기 off: started when it is turned on (WatchCovers)
    }

    private async Task Look()
    {
        if (!CoverOn)
        {
            // 덮기 was turned off in another 한 번 번역 window (they share the setting): this one stops watching and takes its
            // covers off too, so none stays over text that changes unseen
            WatchCovers();
            Covers();
            return;
        }
        if (looking || readBlocks is not { } blocks || readPixels is not { } was) return;
        looking = true;
        try
        {
            ScreenRect rect = area;
            byte[]? kept = watchPixels;
            var (hit, px) = await Task.Run(() =>
            {
                byte[]? b = kept;
                return ScreenGrab.Grab(rect, ref b) ? (CoverBlocks.Touched(blocks, was, b!, rect.Width, rect.Height), b) : ((HashSet<int>?)null, b);
            });
            watchPixels = px;
            if (hit is null || !ReferenceEquals(blocks, readBlocks) || hit.SetEquals(touched)) return;
            touched.Clear();
            touched.UnionWith(hit);
            Covers();
        }
        finally
        {
            looking = false;
        }
    }

    /// The screen under every cover may change unseen (a pause, a reading in another language): all off until read.
    private void Unseen()
    {
        if (readBlocks is { } b) touched.UnionWith(Enumerable.Range(0, b.Count));
        Covers();
    }

    private string? coverState; // the last state Covers logged: a line only when it changes

    private void Covers()
    {
        if (overlay is null) return;
        if (!CoverOn || paused || readBlocks is not { } b)
        {
            overlay.ClearCovers();
            Note(!CoverOn ? "off" : paused ? "paused" : "no reading");
            return;
        }
        var list = new List<(CoverBlock block, string text)>();
        int matched = 0;
        for (int i = 0; i < b.Count; i++)
            if (known.TryGetValue(Normalize(b[i].Source), out var t))
            {
                matched++;
                if (!touched.Contains(i)) list.Add((b[i], t));
            }
        overlay.SetCovers(list);
        overlay.FadeCovers(!wheeling);
        // counts and places only, no text: what tells why a cover is missing on someone's screen
        string first = list.Count > 0 ? $", first {CoverBlocks.Cover(list[0].block, area.Width, area.Height)} back {list[0].block.Back} fore {list[0].block.Fore}" : "";
        Note($"{b.Count} blocks, {matched} known, {touched.Count} changed, {list.Count} {(wheeling ? "faded (wheel)" : "shown")} in {overlay.ActualWidth:0}x{overlay.ActualHeight:0}{first}");
    }

    private void Note(string state)
    {
        if (state == coverState) return;
        coverState = state;
        Log.Write("translate covers: " + state);
    }

    /// Live translation always covers: its panel shows no translation of its own. 한 번 번역 follows 덮기 (D).
    private bool CoverOn => live || Settings.Current.TranslateCover;

    private void ToggleCover()
    {
        Settings.Current.TranslateCover = !Settings.Current.TranslateCover;
        Settings.Save();
        WatchCovers();
        Covers();
        Chrome();
        // the other 한 번 번역 windows share the setting and follow it at once: one that stopped watching when it went
        // off (Look) would otherwise show no cover, and a filled dot, once it is back on. Of their panel only the dot
        // is drawn again: Chrome would put the idle line over what their status says (a translation under way)
        foreach (var w in Application.Current?.Windows.OfType<TranslateWindow>().Where(w => w != this && !w.live && !w.area.IsEmpty && !w.closed).ToList() ?? [])
        {
            w.WatchCovers();
            w.Covers();
            w.CoverDot();
        }
    }

    private Ellipse? coverDot; // 덮기's dot, as Chrome last put it at the foot

    private void CoverDot()
    {
        if (coverDot is not { } dot) return;
        bool on = Settings.Current.TranslateCover;
        dot.Fill = on ? Theme.P.Accent : Brushes.Transparent;
        dot.Stroke = on ? null : Theme.P.TextFaint;
    }

    /// 덮기 at the foot: a dot filled while it is on.
    private FrameworkElement CoverButton()
    {
        var b = (Panel)Button(Tr("덮기", "Cover"), "D", ToggleCover);
        var dot = coverDot = new Ellipse
        {
            Width = 6,
            Height = 6,
            StrokeThickness = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        CoverDot();
        b.Children.Insert(0, dot);
        b.ToolTip = Tr("원래 글자 위에 번역 덮어 보기", "Show the translation over the original text");
        return b;
    }

    /// QA: no more readings; the covers stay as they are.
    public void StopForQa() => tick.Stop();

    /// QA: the wheel turned at `at`, as WheelWatch reports it.
    public void WheelForQa(Native.Win32.POINT at, int turn) => OnWheel(at, turn);

    /// QA: the blocks' texts and the translations kept for them, and the panel's.
    public string KnownForQa => string.Join("\n", known.Select(k => $"{k.Key} => {k.Value}")) + "\n-- panel\n" + output.Text;

    /// QA: the first 한 번 번역 of a picture given (null without one), to wait for it.
    public Task? OnceForQa { get; private set; }

    /// QA: the status line as it reads now.
    public string StatusForQa => status.Text;

    /// QA: the overlay as it is now (null without an area).
    public TranslateOverlay? OverlayForQa => overlay;

    /// QA: the panel as an off-screen picture draws it (no acrylic).
    public FrameworkElement FrameForQa()
    {
        frame.Background = Theme.P.Solid;
        return frame;
    }
}
