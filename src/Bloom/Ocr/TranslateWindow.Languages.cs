using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The head's two language chips, 읽을 언어 → 번역할 언어, each opening the searchable list (LanguageMenu); both are
/// settings (OcrLanguage, TranslateTo) and both start at 자동. A new reading language reads the area again (live at
/// once, 한 번 번역 from the screen as it is now); a new target translates again. Without an area (text from the OCR
/// view) there is nothing to read again, so only the target shows.
internal sealed partial class TranslateWindow
{
    /// A click on a chip while its list is open closes the list on its way in: not opened again for this long after.
    private const long ReopenAfterMs = 250;

    private SmoothBorder? readChip, targetChip;
    private long menuClosedAt;

    private static string ReadingTitle => Tr("인식 언어", "Recognition language");

    private static string TargetTitle => Tr("번역할 언어", "Target Language");

    private void LanguageChips()
    {
        readChip = null;
        if (!area.IsEmpty)
        {
            readChip = LanguageChip(Settings.Current.OcrLanguage, ReadingTitle, true);
            chips.Children.Add(readChip);
            var arrow = Theme.T("→", 11.5, Theme.P.TextFaint, Theme.Regular, false);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrow.Margin = new Thickness(5, 0, 0, 0);
            chips.Children.Add(arrow);
        }
        targetChip = LanguageChip(Settings.Current.TranslateTo, Tr("번역할 언어 (자동: 한국어는 영어로, 다른 언어는 한국어로)", "Target language (Auto: Korean to English, other languages to Korean)"), false);
        chips.Children.Add(targetChip);
    }

    /// A chip like the others with a ▾, its line lit while its list is open.
    private SmoothBorder LanguageChip(string setting, string tip, bool reading)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Theme.T(OcrLanguages.Find(setting)?.Name ?? Tr("자동", "Auto"), 11.5, Theme.P.TextDim, Theme.Medium, false));
        var chevron = Theme.Glyph(G.Down, 8, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.Margin = new Thickness(5, 1, 0, 0);
        sp.Children.Add(chevron);
        var b = new SmoothBorder
        {
            Child = sp,
            Background = Theme.P.Tile,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(7, 1, 7, 2),
            Margin = new Thickness(reading ? 6 : 5, 0, 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            OpenMenu(reading);
            e.Handled = true;
        };
        return b;
    }

    private void OpenMenu(bool reading)
    {
        if ((reading ? readChip : targetChip) is not { } chip) return;
        if (Environment.TickCount64 - menuClosedAt < ReopenAfterMs) return;
        Activate(); // the search line takes the keys (a live panel opens without the keyboard)
        string setting = reading ? Settings.Current.OcrLanguage : Settings.Current.TranslateTo;
        chip.BorderBrush = Theme.P.Accent;
        menu.Open(chip, reading ? ReadingTitle : TargetTitle, OcrLanguages.Find(setting)?.Tag ?? OcrLanguages.Auto,
            reading ? Tr("PC 언어", "PC language") : null, v => Picked(reading, v));
    }

    private void MenuClosed()
    {
        menuClosedAt = Environment.TickCount64;
        foreach (var chip in new[] { readChip, targetChip })
            if (chip is not null) chip.BorderBrush = Brushes.Transparent;
    }

    private void Picked(bool reading, string tag)
    {
        var s = Settings.Current;
        if (reading)
        {
            if (tag == s.OcrLanguage) return;
            s.OcrLanguage = tag;
            Settings.Save();
            Chrome();
            _ = ReadAgain();
            return;
        }
        if (tag == s.TranslateTo) return;
        s.TranslateTo = tag;
        Settings.Save();
        Chrome();
        Again();
    }

    /// The area read again in the new reading language: live, the next reading is at once and is translated without
    /// waiting for a second one; 한 번 번역, the screen as it is now (the panel and the covers are not in it).
    private async Task ReadAgain()
    {
        if (area.IsEmpty) return;
        if (live)
        {
            lastPixels = null;
            settleNow = true;
            await Read();
            return;
        }
        try
        {
            Unseen();
            Status(Tr("화면을 읽는 중…", "Reading screen…"));
            ScreenRect rect = area;
            var px = await Task.Run(() => ScreenGrab.Grab(rect));
            if (px is null)
            {
                Status();
                return;
            }
            var (big, w, h, scale) = await Task.Run(() => ScreenGrab.ForOcr(px, rect.Width, rect.Height));
            var r = await Ocr.Recognize(big, w, h, host.OcrLanguage());
            if (r is null || r.Text.Trim().Length == 0)
            {
                Status(Tr("인식된 글자 없음", "No text recognized"));
                return;
            }
            readIn = r.Language;
            var blocks = await Task.Run(() => CoverBlocks.Make(r.Lines, scale, px, rect.Width, rect.Height));
            Have(blocks, px);
            await Translate(r.Text.Trim(), blocks);
        }
        catch (Exception e)
        {
            Log.Error("translate read again", e);
        }
    }

    /// QA: the list one of the chips opens, with `query` typed, out of its popup, and where its chip is in the panel (DIPs).
    public (SmoothBorder card, Point at) LanguageMenuForQa(bool reading, string query)
    {
        var chip = (reading ? readChip : targetChip)!;
        MenuClosed(); // the other chip's line off
        chip.BorderBrush = Theme.P.Accent;
        string setting = reading ? Settings.Current.OcrLanguage : Settings.Current.TranslateTo;
        var card = new LanguageMenu().Sample(reading ? ReadingTitle : TargetTitle, OcrLanguages.Find(setting)?.Tag ?? OcrLanguages.Auto, reading ? Tr("PC 언어", "PC language") : null, query);
        frame.UpdateLayout();
        return (card, chip.TranslatePoint(new Point(0, chip.ActualHeight), frame));
    }
}
