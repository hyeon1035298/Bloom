using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Cards of one width in rows, as many in a row as have `least` each; the rows of a set that does not fit in one are
/// evened out (five cards in a room for four stand three and two). Every card is as tall as the tallest.
internal sealed class CardRows(double least, double gap) : Panel
{
    private double wide, tall;
    private int columns = 1;

    /// The narrowest a card can be, for the cards it is given next.
    public double Least
    {
        set => least = value;
    }

    /// The columns there are room for at most, and how many they count as at least: fewer cards leave the rest empty.
    public int Most { get; init; } = int.MaxValue;

    public int Fewest { get; init; } = 1;

    /// What does not fit in one row is not shown.
    public bool OneRow { get; init; }

    private int Rows => OneRow ? 1 : (Children.Count + columns - 1) / columns;

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = Children.Count;
        if (count == 0) return default;
        double room = double.IsFinite(availableSize.Width) ? availableSize.Width : least * count + gap * (count - 1);
        int fit = Math.Clamp((int)((room + gap) / (least + gap)), 1, Most);
        int rows = OneRow ? 1 : (count + fit - 1) / fit;
        columns = rows == 1 ? Math.Min(fit, Math.Max(count, Fewest)) : (count + rows - 1) / rows;
        wide = Math.Max(0, (room - gap * (columns - 1)) / columns);
        tall = 0;
        for (int i = 0; i < count; i++)
        {
            bool shown = !OneRow || i < columns;
            Children[i].Measure(shown ? new Size(wide, double.PositiveInfinity) : default);
            if (shown) tall = Math.Max(tall, Children[i].DesiredSize.Height);
        }
        return new Size(room, tall * Rows + gap * (Rows - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < Children.Count; i++)
        {
            int row = i / columns, column = i % columns;
            Children[i].Arrange(OneRow && row > 0 ? default : new Rect(column * (wide + gap), row * (tall + gap), wide, tall));
        }
        return finalSize;
    }
}
