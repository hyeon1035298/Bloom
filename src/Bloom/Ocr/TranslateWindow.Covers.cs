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

    /// The area with its line (live) and its covers, shown before the panel so the panel stays above it.
    private void ShowOverlay()
    {
        if (area.IsEmpty) return;
        overlay = new TranslateOverlay(area, border: live);
        overlay.Show();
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
        if (watch is null)
        {
            watch = new DispatcherTimer { Interval = tick.Interval };
            watch.Tick += async (_, _) => await Look();
            Closed += (_, _) => watch.Stop();
        }
        watch.Start();
    }

    private async Task Look()
    {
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
        if (!Settings.Current.TranslateCover || paused || readBlocks is not { } b)
        {
            overlay.ClearCovers();
            Note(!Settings.Current.TranslateCover ? "off" : paused ? "paused" : "no reading");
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
        // counts and places only, no text: what tells why a cover is missing on someone's screen
        string first = list.Count > 0 ? $", first {CoverBlocks.Cover(list[0].block, area.Width, area.Height)} back {list[0].block.Back} fore {list[0].block.Fore}" : "";
        Note($"{b.Count} blocks, {matched} known, {touched.Count} changed, {list.Count} shown in {overlay.ActualWidth:0}x{overlay.ActualHeight:0}{first}");
    }

    private void Note(string state)
    {
        if (state == coverState) return;
        coverState = state;
        Log.Write("translate covers: " + state);
    }

    private void ToggleCover()
    {
        Settings.Current.TranslateCover = !Settings.Current.TranslateCover;
        Settings.Save();
        Covers();
        Chrome();
    }

    /// 덮기 at the foot: a dot filled while it is on.
    private FrameworkElement CoverButton()
    {
        bool on = Settings.Current.TranslateCover;
        var b = (Panel)Button(Tr("덮기", "Cover"), "D", ToggleCover);
        var dot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = on ? Theme.P.Accent : Brushes.Transparent,
            Stroke = on ? null : Theme.P.TextFaint,
            StrokeThickness = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        b.Children.Insert(0, dot);
        b.ToolTip = Tr("원래 글자 위에 번역 덮어 보기", "Show the translation over the original text");
        return b;
    }

    /// QA: no more readings; the covers stay as they are.
    public void StopForQa() => tick.Stop();

    /// QA: the blocks' texts and the translations kept for them, and the panel's.
    public string KnownForQa => string.Join("\n", known.Select(k => $"{k.Key} => {k.Value}")) + "\n-- panel\n" + output.Text;

    /// QA: the overlay as it is now (null without an area).
    public TranslateOverlay? OverlayForQa => overlay;

    /// QA: the panel as an off-screen picture draws it (no acrylic).
    public FrameworkElement FrameForQa()
    {
        frame.Background = Theme.P.Solid;
        return frame;
    }
}
