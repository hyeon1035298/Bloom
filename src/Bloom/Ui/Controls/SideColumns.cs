using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A view's sections in columns side by side, LauncherSpace.ColumnGap apart. Each column's box goes LauncherSpace.Side
/// past what stands in it on both sides, as the list's own does, so headers, rows and cards stand in it as they do in the
/// list and a chosen row's plane may reach past its words. Columns that would come out narrower than Least go on under
/// the ones before them.
internal sealed class SideColumns : Panel
{
    /// A column's part of the width beside the others in its line.
    public static readonly DependencyProperty ShareProperty = DependencyProperty.RegisterAttached("Share", typeof(double), typeof(SideColumns), new FrameworkPropertyMetadata(1.0));

    public static void SetShare(UIElement el, double share) => el.SetValue(ShareProperty, share);

    private static double ShareOf(UIElement el) => (double)el.GetValue(ShareProperty);

    /// The least room a column's words get.
    public double Least { get; init; } = 220;

    /// Over each line of columns, past the room their headers keep.
    public double Above { get; init; }

    /// Each child's place across `width`, line by line.
    private List<List<(UIElement el, double x, double width)>> Lines(double width)
    {
        double side = LauncherSpace.Side;
        var lines = new List<List<(UIElement, double, double)>>();
        for (int first = 0; first < InternalChildren.Count;)
        {
            int count = InternalChildren.Count - first;
            for (; count > 1; count--)
            {
                double least = double.MaxValue;
                for (int i = first; i < first + count; i++) least = Math.Min(least, ShareOf(InternalChildren[i]));
                if (Words(width, first, count) * least >= Least) break;
            }
            double one = Words(width, first, count), x = 0;
            var line = new List<(UIElement, double, double)>(count);
            for (int i = first; i < first + count; i++)
            {
                double words = one * ShareOf(InternalChildren[i]);
                line.Add((InternalChildren[i], x, words + 2 * side));
                x += words + LauncherSpace.ColumnGap;
            }
            lines.Add(line);
            first += count;
        }
        return lines;
    }

    /// The width a share of 1 comes to when `count` columns from `first` stand in one line.
    private double Words(double width, int first, int count)
    {
        double shares = 0;
        for (int i = first; i < first + count; i++) shares += ShareOf(InternalChildren[i]);
        return Math.Max(0, width - 2 * LauncherSpace.Side - LauncherSpace.ColumnGap * (count - 1)) / shares;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        foreach (var line in Lines(availableSize.Width))
        {
            double tall = 0;
            foreach (var (el, _, width) in line)
            {
                el.Measure(new Size(width, double.PositiveInfinity));
                tall = Math.Max(tall, el.DesiredSize.Height);
            }
            height += Above + tall;
        }
        return new Size(availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (var line in Lines(finalSize.Width))
        {
            double tall = 0;
            foreach (var (el, _, _) in line) tall = Math.Max(tall, el.DesiredSize.Height);
            y += Above;
            foreach (var (el, x, width) in line) el.Arrange(new Rect(x, y, width, el.DesiredSize.Height));
            y += tall;
        }
        return finalSize;
    }
}
