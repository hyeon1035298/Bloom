using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Two cards of lines side by side, as high as each other. Where the page is too narrow for them they are one card: the
/// second right under the first, the corners between them square and its lines as near as those of one card. A window made
/// wider or narrower moves them by itself, with no line built again.
internal sealed class PairedCards : Panel
{
    /// Between the two, and the width under which a card would cut its lines.
    private const double Gap = 10, Least = 310;

    private readonly SmoothBorder first;
    private readonly SmoothBorder? second;
    private readonly double pad; // a card's own, on all four sides

    /// `second`: null where all the lines are in the first, which then stands alone in its column.
    public PairedCards(SmoothBorder first, SmoothBorder? second)
    {
        (this.first, this.second, pad) = (first, second, first.Padding.Left);
        Children.Add(first);
        if (second is not null) Children.Add(second);
        Join(false);
    }

    /// They stand side by side.
    public bool Paired { get; private set; }

    private void Join(bool paired)
    {
        Paired = paired;
        double corner = Radii.Card.TopLeft;
        first.CornerRadius = paired || second is null ? new CornerRadius(corner) : new CornerRadius(corner, corner, 0, 0);
        if (second is null) return;
        second.CornerRadius = paired ? new CornerRadius(corner) : new CornerRadius(0, 0, corner, corner);
        first.Padding = new Thickness(pad, pad, pad, paired ? pad : 0);
        second.Padding = new Thickness(pad, paired ? pad : 0, pad, pad);
    }

    protected override Size MeasureOverride(Size room)
    {
        bool paired = room.Width >= 2 * Least + Gap;
        if (paired != Paired) Join(paired);
        var each = new Size(paired ? (room.Width - Gap) / 2 : room.Width, double.PositiveInfinity);
        foreach (UIElement e in Children) e.Measure(each);
        double a = first.DesiredSize.Height, b = second?.DesiredSize.Height ?? 0;
        return new Size(double.IsFinite(room.Width) ? room.Width : first.DesiredSize.Width, paired ? Math.Max(a, b) : a + b);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Paired)
        {
            double wide = (size.Width - Gap) / 2;
            first.Arrange(new Rect(0, 0, wide, size.Height));
            second?.Arrange(new Rect(wide + Gap, 0, wide, size.Height));
            return size;
        }
        double over = first.DesiredSize.Height;
        first.Arrange(new Rect(0, 0, size.Width, over));
        if (second is null) return size;
        second.Arrange(new Rect(0, over, size.Width, second.DesiredSize.Height));
        return size;
    }
}
