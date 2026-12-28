using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// What the timer, calendar and system views need of the launcher: rows chosen or lines typed by their cards, and the
/// arrow keys that change what they show (the footer names them, ViewSpec.Arrows).
internal sealed partial class Launcher
{
    /// The selected PC control handles the arrow before navigation gets it.
    private bool StepPart(int steps) => Mode == Mode.Root && box.Text.Length == 0 && sel >= 0 && sel < rows.Count && PartRow.Shown(rows[sel])?.Step(steps) == true;

    /// The calendar's month and the chosen day beside it share the width so; the day never gets less than its words need.
    private const double MonthShare = 824, DayShare = 416, DayLeast = 252;

    /// The view's two columns for the calendar, the list at the right of the month; `on` false: no such column kept.
    private void CalendarColumns(bool on)
    {
        content.ColumnDefinitions[1].MinWidth = !on ? 0 : DayLeast;
        if (!on) return;
        content.ColumnDefinitions[0].Width = new GridLength(MonthShare, GridUnitType.Star);
        content.ColumnDefinitions[1].Width = new GridLength(DayShare, GridUnitType.Star);
    }

    /// Chooses a row without running it (a press on a view's stage beside its buttons).
    public void SelectRow(string id)
    {
        int at = rows.FindIndex(r => r.Item?.Id == id);
        if (at >= 0) Select(at, false);
    }

    /// `item`, shown now, says something else of what Enter does on it: so does the footer where it is the chosen one.
    public void ItemChanged(ResultItem item)
    {
        if (ReferenceEquals(Selected, item)) UpdateChrome();
    }

    /// Puts a line in the search line as if typed: the view shows what it would make.
    public void Write(string line)
    {
        SetBox(line);
        Refresh(false);
        if (IsShowing) FocusBox();
    }

    /// The volume of the card shown (the system view's, or the home's), `steps` up or down, in place.
    public void StepVolume(int steps)
    {
        if (Mode == Mode.System && rows.Select(r => r.Tag).OfType<PcState>().FirstOrDefault() is { } pc)
            PcFader.Step(PcFader.Of(PcPart.Volume, pc), pc, steps);
        else if (rows.Select(r => r.Tag).OfType<VolumeLevel>().FirstOrDefault() is { } volume) volume.By(steps);
    }

    /// ← → with nothing typed: the volume, anywhere in the system view, and on the home while its card is chosen. True
    /// when the key was taken.
    private bool VolumeKey(Key key, bool ctrl, bool shift)
    {
        if (box.Text.Length > 0 || ctrl || shift || key is not (Key.Left or Key.Right)) return false;
        bool onCard = Mode == Mode.Root && !inStrip && sel >= 0 && sel < rows.Count && rows[sel].Tag is VolumeLevel;
        if (Mode != Mode.System && !onCard) return false;
        StepVolume(key == Key.Right ? 1 : -1);
        return true;
    }

    /// Tab in the calendar goes through the day's rows: the arrows are the month's while nothing is typed.
    private bool DayRowKey(Key key)
    {
        if (key != Key.Tab || Mode != Mode.Calendar) return false;
        Move((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
        return true;
    }
}
