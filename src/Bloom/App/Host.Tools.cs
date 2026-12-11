using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// Timers and reminders ringing, and the colour picker.
internal sealed partial class Host
{
    // ── timers, colours ─────────────────────────────────────────────────────────────────────────
    /// A timer or reminder came due: the card at the bottom right (5분 뒤 다시 puts it back).
    public static void Ring(TimerEntry e)
    {
        Log.Write($"timer due: {e.Kind}");
        new AlarmWindow(e, x => Timers.Add(x.Kind, x.Label, DateTime.Now.AddMinutes(5)), Settings.Current.TimerSound).Show();
    }

    /// The colour picker: the frozen screen with a magnifier; the colour picked goes to the recent ones (and its HEX
    /// to the clipboard), then the colour view opens, or with 색을 찍은 뒤 at HEX 복사하고 닫기 only a corner card says so.
    /// Several collected with Shift+click make a palette instead (KeepPicked).
    public async void StartColor()
    {
        if (colorBusy) return;
        colorBusy = true;
        try
        {
            Window.Dismiss();
            await Task.Delay(150);
            var picked = await Ocr.ColorPick.PickSeveral();
            if (picked.Count == 0) return;
            if (picked.Count > 1)
            {
                KeepPicked(picked);
                return;
            }
            var c = picked[0];
            if (ColorCodes.CopiesAfterPick)
            {
                CopyPicked(c);
                return;
            }
            string hex = ColorCodes.Hex(c);
            if (Settings.Current.ColorCopy) Launch.Copy(hex);
            ShowColor(c);
            if (Settings.Current.ColorCopy) Window.ShowToast(ColorFormatActions.Copied(hex));
        }
        catch (Exception e)
        {
            Log.Error("color", e);
        }
        finally
        {
            colorBusy = false;
        }
    }

    /// HEX 복사하고 닫기: the picked colour joins the recent ones and its HEX goes to the clipboard, told by a corner card
    /// (the launcher is closed, so its own toast would not show).
    internal static void CopyPicked(System.Windows.Media.Color c)
    {
        ColorBook.Add(c);
        string hex = ColorCodes.Hex(c);
        bool ok = Launch.Copy(hex);
        Notices.Result(ok, Tr("컬러 피커", "Color Picker"), Launch.Copied(ok, ColorFormatActions.Copied(hex)), ok ? ColorBook.Name(c) : null);
    }

    /// Several colours from one pick: each joins the recent ones (the last picked newest) and together they are kept as a
    /// palette in 최근 팔레트 (SavedPalette.FromPicks); the palette view opens on it, with its HEX list copied as a single
    /// colour's HEX is (찍은 색 바로 복사), or with HEX 복사하고 닫기 the list is copied and a corner card says so.
    internal void KeepPicked(IReadOnlyList<System.Windows.Media.Color> colors)
    {
        foreach (var c in colors) ColorBook.Add(c);
        var saved = SavedPalette.FromPicks(colors);
        ColorBook.AddPalette(saved);
        string list = ColorCodes.HexList(colors);
        if (ColorCodes.CopiesAfterPick)
        {
            bool ok = Launch.Copy(list);
            Notices.Result(ok, Tr("컬러 피커", "Color Picker"), Launch.Copied(ok, ColorFormatActions.CopiedHexes(colors.Count)), ok ? ColorCodes.Codes(colors) : null);
            return;
        }
        if (Settings.Current.ColorCopy) Launch.Copy(list);
        OpenPalette(saved);
        if (Settings.Current.ColorCopy) Window.ShowToast(ColorFormatActions.CopiedHexes(colors.Count));
    }

    /// A colour becomes the current one (newest in the recent list) and the colour view shows it.
    public void ShowColor(System.Windows.Media.Color c)
    {
        ColorBook.Add(c);
        OpenView(Mode.Color);
    }
}
