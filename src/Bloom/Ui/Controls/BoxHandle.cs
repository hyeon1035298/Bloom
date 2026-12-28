using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// A search box along a window's top as the handle the window moves by: only the part past the text drags (on the text, a
/// click places the caret and a drag selects), and only once the mouse really moves.
internal static class BoxHandle
{
    /// `drag` moves the window while the button is held; `focus` gives the box the keys after a click past the text.
    public static void Wire(TextBox box, Action drag, Action focus)
    {
        Point? press = null; // on the empty part, until it moves (drag) or lets go (click)
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            var p = e.GetPosition(box);
            if (box.GetCharacterIndexFromPoint(p, false) >= 0) return; // on the text: the box's own
            press = p;
            e.Handled = true;
        };
        box.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } start) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                press = null;
                return;
            }
            var d = e.GetPosition(box) - start;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            press = null;
            drag();
        };
        box.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (press is null) return;
            press = null; // a click past the text: the caret goes to the end, as the box would put it
            focus();
            box.CaretIndex = box.Text.Length;
            e.Handled = true;
        };
    }
}
