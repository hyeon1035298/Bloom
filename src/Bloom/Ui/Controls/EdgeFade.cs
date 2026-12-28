using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// A list's rows melt away where they run on past its top or its bottom, instead of being cut there, in a style whose bands
/// have it so (StyleBands.Melt). The mask is on the rows alone (not their scroll bar), it is one brush moved in place, and it
/// is there only while something does run past an edge: a list that fits is drawn as if it had none.
internal sealed class EdgeFade
{
    private readonly ScrollViewer scroll;
    private readonly GradientStop top = new() { Offset = 0 }, topEnd = new(Colors.Black, 0), bottomEnd = new(Colors.Black, 1), bottom = new() { Offset = 1 };
    private readonly LinearGradientBrush mask;
    private UIElement? rows;

    /// Something among the rows moves by itself: they are cut at the edge, as under a mask all of them would be drawn
    /// again with each of its frames. Refresh follows a change.
    public bool Moving { get; set; }

    public EdgeFade(ScrollViewer scroll)
    {
        this.scroll = scroll;
        mask = new LinearGradientBrush([top, topEnd, bottomEnd, bottom], default, default) { MappingMode = BrushMappingMode.Absolute };
        scroll.ScrollChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, scroll)) Refresh();
        };
    }

    /// The mask as the list is scrolled now (and in the style shown).
    public void Refresh()
    {
        double depth = Moving ? 0 : StyleForm.Now.Bands.Melt, high = scroll.ViewportHeight;
        double above = scroll.VerticalOffset, below = scroll.ScrollableHeight - above;
        bool runs = depth > 0 && high > 2 * depth && (above > 0.5 || below > 0.5);
        if (!runs)
        {
            if (rows is { OpacityMask: not null }) rows.OpacityMask = null;
            return;
        }
        rows ??= scroll.Template?.FindName("PART_ScrollContentPresenter", scroll) as UIElement;
        if (rows is null) return;
        if (mask.EndPoint.Y != high || topEnd.Offset != depth / high)
        {
            mask.EndPoint = new Point(0, high);
            topEnd.Offset = depth / high;
            bottomEnd.Offset = 1 - depth / high;
        }
        Fade(top, above / depth);
        Fade(bottom, below / depth);
        if (rows.OpacityMask is null) rows.OpacityMask = mask;
    }

    /// The edge's own share: whole while nothing is past it, gone once a fade's depth is (`past` 1), so nothing jumps in
    /// between.
    private static void Fade(GradientStop edge, double past)
    {
        var c = Color.FromArgb((byte)(255 * (1 - Math.Clamp(past, 0, 1))), 0, 0, 0);
        if (edge.Color != c) edge.Color = c;
    }
}
