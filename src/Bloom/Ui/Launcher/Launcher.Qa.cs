using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// Narrow instrumentation for the isolated responsiveness probe; uses the production refresh and renderer.
internal sealed partial class Launcher
{
    internal void QaRender(List<Section> values)
    {
        sections = values;
        Render(values, null);
    }

    internal int QaRowCount => rows.Count;

    internal bool QaOpenUsage()
    {
        if (workspaceTabs is not { IsVisible: true, Value: "home" }) return false;
        workspaceTabs.PickBeside(1);
        if (!showInsights) throw new InvalidOperationException("Usage tab did not open.");
        return true;
    }

    internal void QaCheckCorner()
    {
        if (!cornerPiece.IsVisible) return;
        double width = 0;
        foreach (FrameworkElement action in corner.Children)
            if (action.IsVisible) width += action.ActualWidth;
        if (Math.Abs(cornerPiece.ActualWidth - width) > 1)
            throw new InvalidOperationException("The search toolbar retained a hidden button's space.");
    }

    internal string? QaLastRowId => rows.Count == 0 ? null : rows[^1].Item?.Id;
    internal string QaQueryText => box.Text;
    internal bool QaHasResult(string id) => rows.Exists(row => row.Item?.Id == id);
    internal void QaQuery(string text) => box.Text = text;
    internal DateTime QaCalendarDay => calDay;

    /// `key` as the search line gets it: the window's handlers first, then the line's own.
    internal void QaPress(Key key)
    {
        if (PresentationSource.FromVisual(box) is { } source)
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }

    /// A paste of `text` as Ctrl+V makes one (the box's Pasting handlers first), without the system clipboard.
    internal void QaPaste(string text)
    {
        box.Focus();
        var e = new System.Windows.DataObjectPastingEventArgs(new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, text), false, System.Windows.DataFormats.UnicodeText);
        box.RaiseEvent(e);
        if (!e.CommandCancelled) box.SelectedText = text;
    }
}
