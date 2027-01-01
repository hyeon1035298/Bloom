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

    // A short window keeps all six weeks beside the scrollable agenda instead of squeezing them under it.
    private const double MonthShare = 824, DayShare = 416, DayLeast = 244;
    private bool calendarLayout;

    private void CalendarColumns(bool on)
    {
        if (calendarLayout != on)
        {
            calendarLayout = on;
            if (on)
            {
                content.SizeChanged += CalendarResized;
                PreviewKeyDown += CalendarPeriodKey;
            }
            else
            {
                content.SizeChanged -= CalendarResized;
                PreviewKeyDown -= CalendarPeriodKey;
                content.ColumnDefinitions[1].MinWidth = 0;
                listArea.Height = double.NaN;
                listArea.VerticalAlignment = VerticalAlignment.Stretch;
                month.Margin = default;
            }
        }
        if (on) FitCalendar(content.RenderSize);
    }

    private void CalendarResized(object sender, SizeChangedEventArgs e)
    {
        bool wasAbove = Grid.GetColumn(listArea) == 0;
        FitCalendar(e.NewSize);
        if (wasAbove != (Grid.GetColumn(listArea) == 0) && sel > 0) FollowSelection(renderVersion);
    }

    private void FitCalendar(Size room)
    {
        bool above = DayHead.Above(room);
        content.ColumnDefinitions[1].MinWidth = above ? 0 : DayLeast;
        content.ColumnDefinitions[0].Width = new GridLength(MonthShare, GridUnitType.Star);
        content.ColumnDefinitions[1].Width = above ? new GridLength(0) : new GridLength(DayShare, GridUnitType.Star);
        Grid.SetColumn(listArea, above ? 0 : 1);
        listArea.VerticalAlignment = above ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        listArea.Height = above ? DayHead.Band : double.NaN;
        month.Margin = above ? new Thickness(0, DayHead.Band, 0, 0) : default;
        month.BorderThickness = above ? default : new Thickness(0, 0, 1, 0);
        double side = above ? LauncherSpace.Side : LauncherSpace.RowEdge;
        month.Padding = new Thickness(side, above ? 6 : 12, side, 12);
    }

    // Like other tool tabs, this works without moving the caret or replacing the selected result.
    private void CalendarPeriodKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || (Keyboard.Modifiers & ~ModifierKeys.Shift) != ModifierKeys.Control
            || actions.IsOpen || Busy) return;
        e.Handled = true;
        if (!e.IsRepeat) month.SetWeek(!month.Week);
    }

    internal void PickCalendarDay(DateTime day)
    {
        CalendarGo(day);
        if (IsShowing) FocusBox();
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
