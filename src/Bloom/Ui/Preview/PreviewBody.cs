using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// What a file's preview (PreviewPane) has between its head and its buttons: the picture, video, text or rows large, and
/// the facts under it. Many facts scroll in their own place where the pane has room for both. In a lower one every fact is
/// there under the large one's least, and the scroller around moves the whole.
internal sealed class PreviewBody : Panel
{
    /// How tall the large one is: all that the facts leave (a picture), as tall as it needs up to that and scrolling in
    /// itself (a text), or as tall as it needs with the scroller around moving it (rows, lines of its own).
    public enum Tall { Fill, Own, Whole }

    /// The large one's least height, the gap over it with it: an emoji with a name of two lines still has its facts
    /// whole under it in the launcher's own height. The most height the facts take from it.
    private const double LeastLarge = 104, MostFacts = 190;

    private readonly FrameworkElement large, facts;
    private double room;
    private Tall takes;

    public PreviewBody(FrameworkElement large, ScrollViewer facts)
    {
        (this.large, this.facts) = (large, facts);
        Children.Add(large);
        Children.Add(facts);
    }

    /// The height between the head and the buttons.
    public double Room
    {
        set
        {
            if (room == value) return;
            room = value;
            InvalidateMeasure();
        }
    }

    public Tall Takes
    {
        get => takes;
        set
        {
            if (takes == value) return;
            takes = value;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = availableSize.Width;
        facts.Measure(new Size(wide, double.PositiveInfinity));
        double most = facts.Margin.Top + MostFacts;
        if (facts.DesiredSize.Height > most && LeastLarge + most <= room) facts.Measure(new Size(wide, most));
        double under = facts.DesiredSize.Height, free = Math.Max(LeastLarge, room - under);
        if (takes == Tall.Fill)
        {
            large.Measure(new Size(wide, free));
            return new Size(wide, LeastLarge + under); // the scroller stretches it to its own height when that is more
        }
        large.Measure(new Size(wide, double.PositiveInfinity));
        if (takes == Tall.Own && large.DesiredSize.Height > free) large.Measure(new Size(wide, free));
        return new Size(wide, large.DesiredSize.Height + under);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double about = facts.DesiredSize.Height, over = Math.Max(0, takes == Tall.Fill ? finalSize.Height - about : large.DesiredSize.Height);
        large.Arrange(new Rect(0, 0, finalSize.Width, over));
        facts.Arrange(new Rect(0, over, finalSize.Width, about));
        return finalSize;
    }
}
