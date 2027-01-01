using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The keyboard kept through a panel's being built again: what stands where the focused button or box stood gets it, so a
/// chip pressed with Space can be left with Tab for the next one.
internal static class KeptFocus
{
    /// `build` takes out what is in `root` and puts the new in. Nothing is focused that was not.
    public static void Through(Visual root, Action build)
    {
        var path = Path(root, Keyboard.FocusedElement as Visual);
        build();
        if (path is null) return;
        DependencyObject at = root;
        foreach (int i in path)
        {
            if (i >= VisualTreeHelper.GetChildrenCount(at)) return;
            at = VisualTreeHelper.GetChild(at, i);
        }
        if (at is not UIElement { Focusable: true } same) return;
        if (same is TextBox box) box.CaretIndex = box.Text.Length;
        Keyboard.Focus(same);
    }

    /// The way down from `root` to `leaf`, child by child; null when it is not in it.
    private static List<int>? Path(Visual root, DependencyObject? leaf)
    {
        var path = new List<int>();
        for (var at = leaf; at is Visual && at != root; at = VisualTreeHelper.GetParent(at))
        {
            if (VisualTreeHelper.GetParent(at) is not { } parent) return null;
            int i = 0;
            while (VisualTreeHelper.GetChild(parent, i) != at) i++;
            path.Insert(0, i);
        }
        return path.Count > 0 ? path : null;
    }
}
