using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The window layout's groups of places side by side, each its header over two lines of tiles. On a launcher wide enough
/// for all of them they reach from edge to edge; on a narrower one they go on in the next line.
internal sealed class PlaceGroups : Panel
{
    /// Between two groups that stand together, the least there may be so that they fit in one line, and between two lines
    /// of them.
    private const double Gap = 17, LeastGap = 8, LineGap = 6;

    /// How many groups the view has with nothing typed: fewer stay together at the left.
    private readonly int whole;

    public PlaceGroups(int whole)
    {
        this.whole = whole;
        Margin = new Thickness(LauncherSpace.Side - PlaceTile.Inset, 0, LauncherSpace.Side - PlaceTile.Inset, 0);
    }

    /// A group of `count` places under its header; returns the panel its tiles go into.
    public Panel AddGroup(string title, int count)
    {
        var header = Section2.Header(title, null);
        // the header's own room, less what a tile keeps free over its picture
        header.Margin = new Thickness(PlaceTile.Inset, LauncherSpace.HeadAbove, PlaceTile.Inset, LauncherSpace.HeadBelow - PlaceTile.Inset - 1);
        var tiles = new WrapPanel { Width = (count + 1) / 2 * PlaceTile.Width, HorizontalAlignment = HorizontalAlignment.Left };
        var group = new StackPanel();
        group.Children.Add(header);
        group.Children.Add(tiles);
        Children.Add(group);
        return tiles;
    }

    protected override Size MeasureOverride(Size room)
    {
        foreach (UIElement g in InternalChildren) g.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double height = 0, width = 0;
        foreach (var line in Lines(room.Width))
        {
            height += (height > 0 ? LineGap : 0) + line.High;
            width = Math.Max(width, line.Wide + (line.Groups.Count - 1) * Gap);
        }
        return new(double.IsInfinity(room.Width) ? width : room.Width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double y = 0;
        var lines = Lines(size.Width);
        bool spread = lines.Count == 1 && InternalChildren.Count == whole && whole > 1;
        foreach (var (groups, wide, high) in lines)
        {
            double free = groups.Count > 1 ? Math.Max(0, size.Width - wide) / (groups.Count - 1) : 0, gap = spread ? free : Math.Min(Gap, free), x = 0;
            foreach (var g in groups)
            {
                g.Arrange(new Rect(Math.Round(x), y, g.DesiredSize.Width, high));
                x += g.DesiredSize.Width + gap;
            }
            y += high + LineGap;
        }
        return size;
    }

    /// The groups in lines that `room` holds, with each line's groups' own width.
    private List<(List<UIElement> Groups, double Wide, double High)> Lines(double room)
    {
        var lines = new List<(List<UIElement> Groups, double Wide, double High)>();
        foreach (UIElement g in InternalChildren)
        {
            var size = g.DesiredSize;
            if (lines.Count > 0 && lines[^1] is var last && last.Wide + size.Width + last.Groups.Count * LeastGap <= room)
            {
                last.Groups.Add(g);
                lines[^1] = (last.Groups, last.Wide + size.Width, Math.Max(last.High, size.Height));
            }
            else lines.Add(([g], size.Width, size.Height));
        }
        return lines;
    }
}
