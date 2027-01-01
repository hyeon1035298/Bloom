using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The groups of icons of one strip (FavStrip) with a hairline between two: beside each other while the width holds them on
/// one line, else one above the other. Each of two stands in a box tagged with its block's key, by which 홈 편집 finds it.
internal sealed class StripRow : Panel
{
    /// The hairline from the cells' ends, beside each other and one above the other.
    private const double LineEnds = 16, FoldEnds = 12;

    private readonly StripCells[] groups;
    private readonly FrameworkElement[] boxes;
    private readonly Border? line;
    private double view = double.PositiveInfinity; // the width the strip shows of it (WidthIn)
    private StripPlan plan;

    public StripRow(IReadOnlyList<(string Key, StripCells Cells)> parts)
    {
        groups = [.. parts.Select(p => p.Cells)];
        boxes = parts.Count == 1 ? [groups[0]] : [.. parts.Select(p => new HomeCardBox { Tag = p.Key, Child = p.Cells })];
        foreach (var box in boxes) Children.Add(box);
        if (parts.Count > 1) Children.Add(line = new Border { Background = Theme.P.Line, IsHitTestVisible = false });
    }

    private int First => groups[0].Children.Count;
    private int Second => groups.Length > 1 ? groups[1].Children.Count : 0;

    private StripPlan PlanFor(double width) => StripPlan.Of(width, First, Second);

    /// How wide the row is to be in a strip that shows `width` of it, by which its cells lie: more than that where they need
    /// it and the strip scrolls; NaN where the strip is as wide as its cells (infinite).
    public double WidthIn(double width)
    {
        if (!width.Equals(view))
        {
            view = width;
            InvalidateMeasure();
        }
        return double.IsFinite(width) ? Math.Max(width, PlanFor(width).Wide(First, Second)) : double.NaN;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        plan = PlanFor(view);
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        for (int i = 0; i < boxes.Length; i++)
        {
            if (groups[i].Lay(i == 0 ? plan.First : plan.Second, plan.Cell)) boxes[i].InvalidateMeasure();
            boxes[i].Measure(free);
        }
        Size one = boxes[0].DesiredSize;
        if (line is null) return one;
        line.Measure(free);
        Size other = boxes[1].DesiredSize;
        return plan.Beside ? new Size(one.Width + StripPlan.Divider + other.Width, Math.Max(one.Height, other.Height))
            : new Size(Math.Max(one.Width, other.Width), one.Height + StripPlan.Fold + other.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size one = boxes[0].DesiredSize;
        boxes[0].Arrange(new Rect(one));
        if (line is null) return finalSize;
        Size other = boxes[1].DesiredSize;
        if (plan.Beside)
        {
            line.Arrange(new Rect(one.Width + (StripPlan.Divider - 1) / 2, LineEnds, 1, Math.Max(0, one.Height - 2 * LineEnds)));
            boxes[1].Arrange(new Rect(new Point(one.Width + StripPlan.Divider, 0), other));
        }
        else
        {
            line.Arrange(new Rect(FoldEnds, one.Height + (StripPlan.Fold - 1) / 2, Math.Max(0, finalSize.Width - 2 * FoldEnds), 1));
            boxes[1].Arrange(new Rect(new Point(0, one.Height + StripPlan.Fold), other));
        }
        return finalSize;
    }
}
