using System;
using System.Windows;
using Bloom.Native;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    // Both boxes are in the body's coordinates. A header button can be a whole search
    // line above it; keep that negative offset so the menu can open over the field.
    private (Rect? Button, Rect? Viewport) DockToolsArea(FrameworkElement? button)
    {
        if (!body.IsVisible || body.ActualWidth <= 0 || body.ActualHeight <= 0) return default;
        if (revealRail.Running)
        {
            FinishRail();
            // The button's screen position is fixed, but the body's origin has just moved.
            UpdateLayout();
        }
        var page = new Rect(body.RenderSize);
        var main = OwnMonitor();
        var monitor = main;
        Rect? anchor = null;
        if (button is { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 })
        {
            anchor = button.TransformToVisual(body).TransformBounds(new Rect(button.RenderSize));
            page.Union(layout.TranslatePoint(default, body));
            var centre = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
            var point = new Win32.POINT { X = (int)Math.Round(centre.X), Y = (int)Math.Round(centre.Y) };
            monitor = Win32.MonitorFromPoint(point, Win32.MONITOR_DEFAULTTONEAREST);
        }

        Rect VisibleOn(IntPtr screen)
        {
            if (OnMonitor.Area(screen) is not var (work, _)) return Rect.Empty;
            // Both physical corners go through the same visual, including the window's DPI and Bloom's zoom.
            var area = new Rect(body.PointFromScreen(new Point(work.Left, work.Top)), body.PointFromScreen(new Point(work.Right, work.Bottom)));
            return Rect.Intersect(page, area);
        }

        var room = VisibleOn(monitor);
        // Only the button may have crossed the boundary; keep at least the search and a choice visible.
        if (monitor != main && (room.Width < actions.Width || room.Height < PickerSpace.Pane(2)))
        {
            var other = VisibleOn(main);
            if (other.Width >= actions.Width && other.Height >= PickerSpace.Pane(2)) room = other;
        }
        return (anchor, room.Width > 0 && room.Height > 0 ? room : page);
    }
}
