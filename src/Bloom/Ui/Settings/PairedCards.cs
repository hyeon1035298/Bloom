using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// A group's lines in two columns: two cards side by side, line level with line, and under them a card as wide as both for
/// the last of an odd number. Where the page is too narrow for them they are one card: the lines of each right under those
/// of the one before, on a card drawn under all of them. A window made wider or narrower moves them by itself, with no line
/// built again.
internal sealed class PairedCards : Panel
{
    /// Between the cards, and the width under which one of two would cut its lines.
    private const double Gap = 10, Least = 310;

    private readonly LevelLines left, right;
    private readonly List<SmoothBorder> cards = new(); // the left and the right one where there are two, and the last one's
    private readonly List<UIElement> firsts = new(); // the first line of each
    private readonly SmoothBorder one; // the card they are where there is no room for two
    private readonly bool two;
    private readonly double pad; // a card's own, on all four sides
    private readonly Brush? rule;

    /// `left` and `right` have as many lines as each other; `last` the one left over, or none. `card` puts lines in a card,
    /// `rule` is what a card's lines have between them.
    public PairedCards(LevelLines left, LevelLines right, StackPanel last, Func<StackPanel, SmoothBorder> card, Brush? rule = null)
    {
        (this.left, this.right, two, this.rule) = (left, right, left.Children.Count > 0, rule);
        foreach (var lines in new[] { left, right, last })
            if (lines.Children.Count > 0)
            {
                cards.Add(card(lines));
                firsts.Add(lines.Children[0]);
            }
        one = card(new StackPanel());
        pad = one.Padding.Left;
        Children.Add(one);
        foreach (var c in cards) Children.Add(c);
        Join(false);
    }

    /// Two of them stand side by side.
    public bool Paired { get; private set; }

    private void Join(bool paired)
    {
        Paired = paired;
        one.Visibility = paired ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < cards.Count; i++)
        {
            bool begins = paired || i == 0, ends = paired || i == cards.Count - 1;
            (cards[i].Background, cards[i].OuterLine) = paired ? (one.Background, one.OuterLine) : (null, null);
            cards[i].Padding = new Thickness(pad, begins ? pad : 0, pad, ends ? pad : 0);
            if (firsts[i] is SmoothBorder first) first.TopLine = begins ? null : rule;
        }
    }

    protected override Size MeasureOverride(Size room)
    {
        bool paired = two && room.Width >= 2 * Least + Gap;
        if (paired != Paired) Join(paired);
        var whole = new Size(room.Width, double.PositiveInfinity);
        var half = paired ? new Size((room.Width - Gap) / 2, double.PositiveInfinity) : whole;
        one.Measure(whole);
        // first every line as high as it is by itself, also one that changed under a card that did not
        left.Loose();
        right.Loose();
        for (int i = 0; i < cards.Count; i++) Anew(cards[i], i < 2 && two ? half : whole);
        if (paired && LevelLines.Level(left, right))
            for (int i = 0; i < 2; i++) Anew(cards[i], half);
        double tall = 0, wide = 0;
        foreach (var (card, at) in Places(room.Width)) (tall, wide) = (Math.Max(tall, at.Bottom), Math.Max(wide, card.DesiredSize.Width));
        return new Size(double.IsFinite(room.Width) ? room.Width : wide, tall);
    }

    private static void Anew(SmoothBorder card, Size room)
    {
        card.InvalidateMeasure();
        card.Measure(room);
    }

    /// Where each card stands in that width, as high as it asked to be.
    private IEnumerable<(SmoothBorder card, Rect at)> Places(double width)
    {
        double y = 0, half = Math.Max(0, (width - Gap) / 2);
        for (int i = 0; i < cards.Count; i++)
        {
            double tall = cards[i].DesiredSize.Height;
            if (Paired && i == 0) yield return (cards[i], new Rect(0, 0, half, tall));
            else if (Paired && i == 1)
            {
                yield return (cards[i], new Rect(half + Gap, 0, half, tall));
                y = tall + Gap;
            }
            else
            {
                yield return (cards[i], new Rect(0, y, double.IsFinite(width) ? width : cards[i].DesiredSize.Width, tall));
                y += tall;
            }
        }
    }

    protected override Size ArrangeOverride(Size size)
    {
        double tall = 0;
        foreach (var (card, at) in Places(size.Width))
        {
            card.Arrange(at);
            tall = Math.Max(tall, at.Bottom);
        }
        one.Arrange(new Rect(0, 0, size.Width, tall));
        return size;
    }
}
