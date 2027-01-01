using System;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The two language chips, 읽을 언어 → 번역할 언어, each opening the searchable list (LanguageMenu); both are
/// settings (OcrLanguage, TranslateTo) and both start at 자동. A new reading language reads the area again (live at
/// once, 한 번 번역 from the screen as it is now); a new target translates again. Without an area (text from the OCR
/// view) there is nothing to read again, so only the target shows.
internal sealed partial class TranslateWindow
{
    private PickChip? readChip, targetChip;

    private static string ReadingTitle => Tr("인식 언어", "Recognition language");

    private static string TargetTitle => Tr("번역할 언어", "Target Language");

    private void LanguageChips()
    {
        readChip = null;
        if (!area.IsEmpty)
        {
            readChip = LanguageChip(Settings.Current.OcrLanguage, ReadingTitle, true);
            chips.Children.Add(readChip);
            readChip.Margin = new Thickness(0, 0, ActionButton.Gap, 0);
        }
        targetChip = LanguageChip(Settings.Current.TranslateTo, Tr("번역할 언어 (자동: 한국어는 영어로, 다른 언어는 한국어로)", "Target language (Auto: Korean to English, other languages to Korean)"), false);
        chips.Children.Add(targetChip);
    }

    private PickChip LanguageChip(string setting, string tip, bool reading)
    {
        var name = OcrLanguages.Find(setting)?.Name ?? Tr("자동", "Auto");
        var chip = PickChip.Choice(name, () => OpenMenu(reading));
        chip.ToolTip = name + "\n" + tip;
        return chip;
    }

    private void OpenMenu(bool reading)
    {
        if ((reading ? readChip : targetChip) is not { } chip) return;
        Activate(); // the search line takes the keys (a live panel opens without the keyboard)
        string setting = reading ? Settings.Current.OcrLanguage : Settings.Current.TranslateTo;
        chip.Held = true;
        menu.Open(chip, reading ? ReadingTitle : TargetTitle, OcrLanguages.Find(setting)?.Tag ?? OcrLanguages.Auto,
            reading ? Tr("PC 언어", "PC language") : null, v => Picked(reading, v));
    }

    private void MenuClosed()
    {
        if (readChip is not null) readChip.Held = false;
        if (targetChip is not null) targetChip.Held = false;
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
    /// waiting for a second one; 한 번 번역, the screen as it is now unless the capture was covered.
    private async Task ReadAgain()
    {
        if (closed || area.IsEmpty) return;
        CancelReading();
        int gen = readGen;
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
            var px = covered ? readPixels : await Task.Run(() => ScreenGrab.Grab(rect));
            if (Stale(gen)) return;
            if (px is null)
            {
                Failed(Tr("인식된 글자 없음", "No text recognized"));
                Status();
                return;
            }
            await Once(px);
        }
        catch (Exception e)
        {
            Log.Error("translate read again", e);
            if (!Stale(gen)) Failed(e.Message);
        }
    }

    /// QA: the list one of the chips opens, with `query` typed, out of its popup, and where its chip is in the panel (DIPs).
    public (SmoothBorder card, Point at) LanguageMenuForQa(bool reading, string query)
    {
        var chip = (reading ? readChip : targetChip)!;
        MenuClosed();
        chip.Held = true;
        string setting = reading ? Settings.Current.OcrLanguage : Settings.Current.TranslateTo;
        var card = new LanguageMenu().Sample(reading ? ReadingTitle : TargetTitle, OcrLanguages.Find(setting)?.Tag ?? OcrLanguages.Auto, reading ? Tr("PC 언어", "PC language") : null, query);
        frame.UpdateLayout();
        return (card, chip.TranslatePoint(new Point(0, chip.ActualHeight), frame));
    }
}
