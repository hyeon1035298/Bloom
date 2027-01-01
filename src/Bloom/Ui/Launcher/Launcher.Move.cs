using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// Moving the launcher: the search line and the footer are its handles. Dragged, it moves (its attached tools with it)
/// and opens there again while the mouse is on that monitor; a double click puts it back in the middle, as Ctrl and a
/// right click do anywhere on it. The search box itself is one where it is empty (BoxHandle).
internal sealed partial class Launcher
{
    private void MakeHandle(FrameworkElement el)
    {
        el.MouseLeftButtonDown += (_, e) =>
        {
            if (OnButton(e.OriginalSource as DependencyObject, el)) return;
            e.Handled = true;
            if (e.ClickCount == 2) Recenter();
            else DragLauncher();
        };
    }

    private void WireBack()
    {
        PreviewMouseRightButtonUp += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || Held) return;
            e.Handled = true; // no menu of what is under the mouse
            Recenter();
        };
    }

    private void DragLauncher()
    {
        Win32.GetWindowRect(Handle, out var was);
        DragMove();
        Win32.GetWindowRect(Handle, out var r);
        // a press that let go where it was (DragMove returns at once) moved nothing: the launcher keeps following the mouse
        if (r.Left != was.Left || r.Top != was.Top) movedTo = new Win32.POINT { X = r.Left, Y = r.Top };
        // onto a screen that has no room for the sidebar, or off it: of one with the same scale there is no word from Windows (Refit)
        if (ScreenOf(OwnMonitor()) is var (work, scale) && RailFitsIn(work, scale) != railFits) PlaceOn(OwnMonitor(), true);
        host.Tools.Layout();
        FocusBox();
    }

    private void Recenter()
    {
        movedTo = null;
        Place();
        host.Tools.Layout();
    }

    /// The search line's own row (its side margins included) as a handle under the bar.
    private static Border HandleUnder() => new() { Background = Brushes.Transparent };
}
