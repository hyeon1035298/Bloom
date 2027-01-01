using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// The rows of the launcher's rail, of which its entries can be dragged up or down. As on the favorites strip (FavStrip) a
/// press takes the mouse and is a click until it has moved a little; then the entry follows the pointer, a line shows
/// where it would land, and it no longer runs.
internal sealed class RailEntries : Grid
{
    /// The line where a dragged one would land: its height, and how much shorter than a row it is at each end.
    private const double MarkerHigh = 3, MarkerEnds = 10;
    private const double DraggedOpacity = 0.85;

    private readonly ChoiceList stack = new();
    private readonly List<(string Id, InvokeBorder Row, Action Run)> entries = [];
    private readonly Rectangle marker = new()
    {
        Height = MarkerHigh,
        RadiusX = MarkerHigh / 2,
        RadiusY = MarkerHigh / 2,
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private readonly EdgeScroll edge = new();
    private readonly ScrollViewer view;
    private int pressAt = -1, dropAt = -1; // the entry pressed, and the one it would go before (-1: it stays)
    private Point pressPoint;
    private bool dragging;
    private Brush? rested; // the dragged row's own ground

    /// Dragged: the entry, and the one it goes before (null: after the last).
    public Action<string, string?>? Reordered { get; init; }

    /// Pressed with the right button: the entry and its row.
    public Action<string, FrameworkElement>? RightClicked { get; init; }

    /// `view`: what the rows scroll in, which a drag near its edges moves.
    public RailEntries(ScrollViewer view)
    {
        this.view = view;
        // the line floats over the rows: nothing moves aside while one is dragged
        var layer = new Canvas { IsHitTestVisible = false };
        layer.Children.Add(marker);
        Children.Add(stack);
        Children.Add(layer);
        MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(stack));
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (pressAt < 0) return;
            e.Handled = true;
            Release(e.GetPosition(stack));
        };
        LostMouseCapture += (_, _) => EndDrag();
    }

    /// Every row and heading, in the order they stand in.
    public UIElementCollection Rows => stack.Children;

    /// `row` is the chosen one, `id` what it stands for (ChoiceList).
    public void Choose(InvokeBorder row, string id) => stack.Choose(row, id);

    /// The side of the chosen row that `row` lies on: 1 under it, -1 over it, 0 for itself. With none chosen every row
    /// lies under.
    public int SideOf(InvokeBorder row) => stack.Chosen is { } on ? Math.Sign(Rows.IndexOf(row) - Rows.IndexOf(on)) : 1;

    /// Empty, for the rows made next. A press or a drag still under way ends with the rows it was on.
    public void Clear()
    {
        if (IsMouseCaptured) ReleaseMouseCapture(); // → EndDrag
        EndDrag();
        entries.Clear();
        stack.Children.Clear();
        stack.Choose(null, null);
    }

    /// `row` as the next entry, `id`; `run` is what a click on it does, the keyboard's and a screen reader's being its own.
    public void Add(string id, InvokeBorder row, Action run)
    {
        int at = entries.Count;
        entries.Add((id, row, run));
        stack.Children.Add(row);
        ButtonPress.On(row).Click = null; // the release is the panel's: it may be a drop
        row.MouseLeftButtonDown += (_, e) =>
        {
            pressAt = at;
            pressPoint = e.GetPosition(stack);
            CaptureMouse();
            e.Handled = true;
        };
        row.MouseRightButtonUp += (_, e) =>
        {
            RightClicked?.Invoke(id, row);
            e.Handled = true;
        };
    }

    /// Where entry `i` stands among the rows, whatever a drag has done to it.
    private Rect PlaceOf(int i)
    {
        var row = entries[i].Row;
        return new Rect((Point)VisualTreeHelper.GetOffset(row), row.RenderSize);
    }

    private void Drag(Point p)
    {
        if (pressAt < 0) return;
        var row = entries[pressAt].Row;
        if (!dragging)
        {
            if (Math.Abs(p.X - pressPoint.X) < RowReorder.Threshold && Math.Abs(p.Y - pressPoint.Y) < RowReorder.Threshold) return;
            dragging = true;
            row.PressLook?.Release();
            rested = row.Background;
            row.Background = Theme.P.Selected;
            row.Opacity = DraggedOpacity;
            row.RenderTransform = new TranslateTransform();
            Panel.SetZIndex(row, 1);
            marker.Fill = Theme.P.Mark;
        }
        ((TranslateTransform)row.RenderTransform).Y = p.Y - pressPoint.Y;
        dropAt = DropAt(p.Y);
        if (dropAt == pressAt || dropAt == pressAt + 1) dropAt = -1; // where it is
        marker.Visibility = dropAt < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (dropAt >= 0)
        {
            // Going up it lands over the one it goes before, going down under the last it passes: at the heading
            // these are its two sides.
            bool down = dropAt > pressAt;
            var beside = PlaceOf(down ? dropAt - 1 : dropAt);
            marker.Width = Math.Max(0, beside.Width - 2 * MarkerEnds);
            Canvas.SetLeft(marker, beside.Left + MarkerEnds);
            Canvas.SetTop(marker, Math.Max(0, (down ? beside.Bottom : beside.Top) - MarkerHigh / 2));
        }
        if (IsMouseCaptured)
            edge.Follow(view, EdgeScroll.Depth(stack.TranslatePoint(p, view).Y, view.ViewportHeight), () => Drag(Mouse.GetPosition(stack)));
    }

    /// The entry one at height `y` goes before: the first whose middle is under it (the dragged one counts where it was).
    private int DropAt(double y)
    {
        int at = 0;
        while (at < entries.Count && PlaceOf(at) is var row && y >= row.Top + row.Height / 2) at++;
        return at;
    }

    private void Release(Point p)
    {
        int from = pressAt, to = dropAt;
        bool wasDrag = dragging;
        if (IsMouseCaptured) ReleaseMouseCapture(); // → EndDrag
        EndDrag();
        if (!wasDrag)
        {
            if (PlaceOf(from).Contains(p)) entries[from].Run();
        }
        else if (to >= 0) Reordered?.Invoke(entries[from].Id, to < entries.Count ? entries[to].Id : null);
    }

    private void EndDrag()
    {
        edge.Stop();
        if (pressAt >= 0) entries[pressAt].Row.PressLook?.Release();
        if (dragging)
        {
            var row = entries[pressAt].Row;
            row.RenderTransform = Transform.Identity;
            row.Opacity = 1;
            row.Background = rested;
            Panel.SetZIndex(row, 0);
        }
        dragging = false;
        pressAt = dropAt = -1;
        marker.Visibility = Visibility.Collapsed;
    }

    /// QA: entry `id` pressed at its middle, moved `dy` down (up when negative) and released there.
    public void DragForQa(string id, double dy)
    {
        pressAt = entries.FindIndex(e => e.Id == id);
        var at = PlaceOf(pressAt);
        pressPoint = new Point(at.X + at.Width / 2, at.Y + at.Height / 2);
        var to = new Point(pressPoint.X, pressPoint.Y + dy);
        Drag(to);
        Release(to);
    }
}
