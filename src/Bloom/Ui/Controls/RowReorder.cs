using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A list row dragged up or down among the rows of its panel whose items can move (ResultItem.MoveTo: the 상용구 list).
/// The row follows the mouse, its neighbours make room, the list scrolls while the mouse is near its top or
/// bottom edge, and the release hands the row it lands next to over to MoveTo. A press that moves less than a few
/// pixels stays a click.
internal static class RowReorder
{
    /// How far a press moves before it is a drag (as the favorites strip; RowDragOut too).
    public const double Threshold = 6;

    private static Drag? drag;

    /// `moved`: after a drop that changed the order, with the moved item's id (the list is drawn again around it).
    public static void Attach(Row row, Action<string> moved)
    {
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            drag?.End();
            if (row.Item?.MoveTo is null || VisualTreeHelper.GetParent(row) is not Panel panel) return;
            drag = new Drag(row, panel, e.GetPosition(panel), moved, true);
        };
        row.PreviewMouseMove += (_, e) =>
        {
            if (drag?.Row != row) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                drag.End();
                return;
            }
            drag.Move(e.GetPosition(drag.Panel));
        };
        row.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (drag?.Row != row) return;
            var d = drag;
            if (d.Started)
            {
                e.Handled = true; // the row's click (paste) stays out of a drag
                d.Move(e.GetPosition(d.Panel)); // the release can be further on than the last move
            }
            d.Drop();
        };
        row.LostMouseCapture += (_, _) =>
        {
            if (drag?.Row == row && drag.Started) drag.End();
        };
    }

    /// QA: `row` pressed at its middle and moved `dy` down (up when negative), the gap open; with `drop`, released
    /// there as the mouse would (→ the item's MoveTo and `moved`).
    public static void DragForQa(Row row, double dy, bool drop, Action<string> moved)
    {
        if (drag?.Row != row)
        {
            drag?.End();
            if (VisualTreeHelper.GetParent(row) is not Panel panel) return;
            drag = new Drag(row, panel, row.TranslatePoint(new Point(row.ActualWidth / 2, row.ActualHeight / 2), panel), moved, false);
        }
        var d = drag;
        d.Move(new Point(d.Press.X, d.Press.Y + dy));
        if (drop) d.Drop();
    }

    private sealed class Drag
    {
        public readonly Row Row;
        public readonly Panel Panel;
        public bool Started;
        public readonly Point Press;
        private readonly Action<string> moved;
        private readonly bool mouse; // a real one (QA's drag has none: the pointer is the user's, elsewhere)
        private List<Row> peers = new();
        private int from = -1, to = -1;
        private RowGap? gap;
        private ScrollViewer? scroll;
        private readonly EdgeScroll edge = new();

        public Drag(Row row, Panel panel, Point press, Action<string> moved, bool mouse)
        {
            this.mouse = mouse;
            Row = row;
            Panel = panel;
            Press = press;
            this.moved = moved;
        }

        /// `p`: the mouse in the panel.
        public void Move(Point p)
        {
            if (!Started)
            {
                if (Math.Abs(p.Y - Press.Y) < Threshold && Math.Abs(p.X - Press.X) < Threshold) return;
                peers = Panel.Children.OfType<Row>().Where(r => r.Item?.MoveTo is not null && r.IsVisible).ToList();
                from = peers.IndexOf(Row);
                if (from < 0 || peers.Count < 2)
                {
                    End();
                    return;
                }
                Started = true;
                gap = new RowGap(Panel, peers.Select(r => (r, r.Item!.Id)).ToList(), Row);
                if (mouse)
                {
                    scroll = Ancestor<ScrollViewer>(Panel);
                    if (scroll is not null) ScrollGlide.End(scroll);
                    // the moves and the release past the row's own edges; last, as taking the mouse sends a move at
                    // once (into this method again, which may end the drag)
                    Row.CaptureMouse();
                    if (!Started) return;
                }
            }
            to = gap!.Follow(p.Y, p.Y - Press.Y);
            if (scroll is not null) edge.Follow(scroll, EdgeScroll.Depth(Panel.TranslatePoint(p, scroll).Y, scroll.ViewportHeight), Follow);
        }

        /// The list moved under a still pointer: the gap and the row follow.
        private void Follow() => Move(Mouse.GetPosition(Panel));

        public void Drop()
        {
            int a = from, b = to;
            bool started = Started;
            var list = peers;
            if (!started || b < 0 || b == a || b == a + 1 || Row.Item is not { MoveTo: { } move } item)
            {
                End();
                return;
            }
            End(land: false);
            var (target, after) = b < list.Count ? (list[b], false) : (list[^1], true);
            if (target.Item is not { } t) return;
            move(t.Id, after);
            moved(item.Id);
            gap?.Land(Panel.Children.OfType<Row>().Where(r => r.Item?.MoveTo is not null).Select(r => (r, r.Item!.Id)));
        }

        public void End(bool land = true)
        {
            if (drag == this) drag = null;
            edge.Stop();
            if (Started)
            {
                Started = false;
                gap?.Release();
                if (land) gap?.Land();
                if (Row.IsMouseCaptured) Row.ReleaseMouseCapture();
            }
        }

        private static T? Ancestor<T>(DependencyObject d) where T : DependencyObject
        {
            for (var p = VisualTreeHelper.GetParent(d); p is not null; p = VisualTreeHelper.GetParent(p))
                if (p is T t) return t;
            return null;
        }
    }
}
