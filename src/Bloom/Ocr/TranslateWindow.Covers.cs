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
/// (CoverBlocks), and when their covers show. A translation's pieces come back block by block (TranslateSegments);
/// the covers show while 덮기 (D) is on, the pieces match their blocks, and the screen under them is the one they were
/// read from: live, a change of the area's pixels takes them off until the new translation is in (or the same text
/// is read again, wherever it moved), and a pause takes them off as nothing watches the screen then; 한 번 번역's come
/// off at the first change of the area (Watch), until its reading language is changed and it reads the area again.
internal sealed partial class TranslateWindow
{
    /// QA: answers in place of the AI, given what would be sent (no call made, nothing of the user's plan spent); while
    /// set, live translation reads no screen either. Null in a real run.
    internal static Func<string, Task<(string? text, string? error)>>? QaTranslate;

    private TranslateOverlay? overlay;
    private IReadOnlyList<CoverBlock>? readBlocks; // the last reading's blocks
    private IReadOnlyList<CoverBlock>? textBlocks; // the blocks of what is shown translated, where its covers go
    private string[]? parts; // its translation block by block; null when it didn't come back in its pieces
    private bool stale; // the screen under the covers may have changed since they were read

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
        readBlocks = CoverBlocks.Make(first.Ocr.Lines, first.Scale, first.Pixels, area.Width, area.Height);
    }

    /// A translation of `blocks` starts: no covers until its pieces are in. Blocks of a new reading lie on the screen as
    /// it is; the same blocks again (다시 번역, another target) keep whether the screen has moved off them since.
    private void Covering(IReadOnlyList<CoverBlock>? blocks)
    {
        if (!ReferenceEquals(blocks, textBlocks)) stale = false;
        textBlocks = blocks;
        parts = null;
        watch?.Stop();
        Covers();
    }

    /// Its pieces came back (null: not in pieces that match the blocks, so no covers).
    private void Covered(string[]? pieces)
    {
        parts = pieces;
        Covers();
        if (pieces is not null && !live && !stale) Watch();
    }

    // 한 번 번역 reads the area once: while its covers are up, the area's pixels are looked at every LiveSeconds (no OCR,
    // no call) and the first change takes them off, as live translation's next reading would
    private DispatcherTimer? watch;
    private string? watchSig;
    private byte[]? watchPixels;
    private bool looking;

    private void Watch()
    {
        watchSig = null; // the screen as it is once the covers are up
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
        if (looking) return;
        looking = true;
        try
        {
            ScreenRect rect = area;
            byte[]? kept = watchPixels;
            var (sig, px) = await Task.Run(() =>
            {
                byte[]? b = kept;
                return ScreenGrab.Grab(rect, ref b) ? (Hash(b, rect), b) : ((string?)null, b);
            });
            watchPixels = px;
            if (sig is null) return;
            if (watchSig is null) watchSig = sig;
            else if (sig != watchSig)
            {
                watch?.Stop();
                watchPixels = null;
                Moved();
            }
        }
        finally
        {
            looking = false;
        }
    }

    /// The screen under the covers may change unseen: off.
    private void Moved()
    {
        if (stale) return;
        stale = true;
        Covers();
    }

    /// Read again and the text is what is shown translated: its pieces back on, over the new reading's blocks (the text
    /// may have moved) when they are the same blocks.
    private void Recover()
    {
        if (!stale || parts is null || textBlocks is not { } was || readBlocks is not { } now || now.Count != was.Count) return;
        for (int i = 0; i < now.Count; i++)
            if (Normalize(now[i].Source) != Normalize(was[i].Source)) return;
        textBlocks = now;
        stale = false;
        Covers();
    }

    private void Covers()
    {
        if (overlay is null) return;
        if (Settings.Current.TranslateCover && !paused && !stale && parts is { } p && textBlocks is { } b && p.Length == b.Count)
            overlay.SetCovers(b.Zip(p, (block, piece) => (block, piece)).ToList());
        else overlay.ClearCovers();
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
        b.ToolTip = Tr("번역을 원래 글자 위에 덮어 보여 주기", "Show the translation over the original text");
        return b;
    }

    /// QA: the overlay as it is now (null without an area).
    public TranslateOverlay? OverlayForQa => overlay;

    /// QA: the panel as an off-screen picture draws it (no acrylic).
    public FrameworkElement FrameForQa()
    {
        frame.Background = Theme.P.Solid;
        return frame;
    }
}
