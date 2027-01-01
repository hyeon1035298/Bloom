using System.Windows;
using System.Windows.Input;
using Bloom.Native;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private bool PicksHome => AtHome && homeGrid.Sheet is not null && !HomeEditing;

    private void ChooseNoRow()
    {
        if (sel >= 0 && sel < rows.Count) rows[sel].Selected = false;
        strip?.Select(-1);
        (sel, inStrip) = (-1, false);
    }

    private bool StartHomeSelection()
    {
        if (!PicksHome || showInsights || inStrip || sel >= 0) return false;
        if (strips.Count > 0)
        {
            var (icons, cell) = FirstIcon();
            SelectIcon(icons, cell);
        }
        else if (rows.Count > 0) Select(0);
        else return false;
        return true;
    }

    // Showing or rearranging the window under a still pointer also raises WPF mouse events.
    // Track the screen position, including moves over the gaps between items.
    private Win32.POINT homePointer;
    private void RememberHomePointer() => Win32.GetCursorPos(out homePointer);

    private void HomePointed(object sender, MouseEventArgs e)
    {
        if (!PicksHome || showInsights || !IsShowing) return;
        var last = homePointer;
        RememberHomePointer();
        if (last.X == homePointer.X && last.Y == homePointer.Y) return;
        if (!homeGrid.IsMouseOver || actions.IsOpen || e.StylusDevice?.TabletDevice.Type == TabletDeviceType.Touch ||
            e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed) return;

        foreach (var part in Up(e.OriginalSource as DependencyObject))
        {
            if (part == homeGrid) break;
            if (part is Row row && rows.IndexOf(row) is >= 0 and var i)
            {
                if (sel != i) Select(i, false);
                return;
            }
            if (part is FavStrip icons && icons.Pointed is >= 0 and var cell)
            {
                if (!inStrip || strip != icons || stripSel != cell) SelectIcon(icons, cell, false);
                return;
            }
        }
    }
}
