using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// What lies over the home's blocks while they are edited: the marks of the gaps and the chosen one's outline, over them the
/// blocks' tools, over those what is being dragged. It is an adorner of what the blocks stand in, so it scrolls with them and takes no part in where
/// they stand. It takes the mouse for all of them, but for the places `Through` names.
internal sealed class HomeEditLayer : Adorner
{
    private readonly ScrollViewer view;
    private readonly UIElement[] parts;
    private Size measured; // the room it was last measured for: its own size is that rounded to whole pixels

    public readonly HomeLineMarks Lines = new();
    public readonly HomeOutline Outline = new();
    public readonly Canvas Tools = new(), Held = new() { IsHitTestVisible = false };

    /// `under`: what the blocks stand in, `view` what scrolls it.
    public HomeEditLayer(UIElement under, ScrollViewer view) : base(under)
    {
        this.view = view;
        parts = [Lines, Outline, Tools, Held];
        foreach (var p in parts) AddVisualChild(p);
    }

    /// Whether the mouse goes through to what is under the layer at a point of it.
    public required Func<Point, bool> Through { get; init; }

    /// The mouse's look at a point of it.
    public required Func<Point, Cursor> Pointer { get; init; }

    protected override int VisualChildrenCount => parts.Length;

    protected override Visual GetVisualChild(int index) => parts[index];

    /// As high as what is in view at least: a press under the last block is one beside the blocks.
    private Size Room => new(AdornedElement.RenderSize.Width, Math.Max(AdornedElement.RenderSize.Height, view.ViewportHeight));

    /// After a layout: the room may have changed without the blocks' own size.
    public void Follow()
    {
        if (IsMeasureValid && measured != Room) InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var room = measured = Room;
        foreach (var p in parts) p.Measure(room);
        return room;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var p in parts) p.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    protected override HitTestResult? HitTestCore(PointHitTestParameters at) => Through(at.HitPoint) ? null : new PointHitTestResult(this, at.HitPoint);

    protected override void OnQueryCursor(QueryCursorEventArgs e)
    {
        if (e.Handled) return;
        e.Cursor = Pointer(e.GetPosition(this));
        e.Handled = true;
    }
}
