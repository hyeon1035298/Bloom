using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The lines of one card beside another's: each can be made as high as the line beside it (Level), so that the two cards
/// end together and their lines run on from one to the other.
internal sealed class LevelLines : StackPanel
{
    private double[] least = []; // how high each line is at the least

    /// Whether the cards were measured with other heights than these: they are measured again then.
    public static bool Level(LevelLines a, LevelLines b)
    {
        double[] rows = [.. a.Heights().Zip(b.Heights(), Math.Max)];
        bool changed = a.SetLeast(rows);
        return b.SetLeast(rows) || changed;
    }

    /// Every line as high as it is by itself.
    public void Loose() => SetLeast([]);

    /// A line has another height than before, as in a window made smaller: the cards are made level anew.
    protected override void OnChildDesiredSizeChanged(UIElement child)
    {
        Loose();
        base.OnChildDesiredSizeChanged(child);
    }

    private double[] Heights() => [.. InternalChildren.Cast<UIElement>().Select(line => line.DesiredSize.Height)];

    private bool SetLeast(double[] rows)
    {
        if (rows.SequenceEqual(least)) return false;
        least = rows;
        InvalidateMeasure();
        InvalidateArrange();
        return true;
    }

    private double Tall(int i) => Math.Max(InternalChildren[i].DesiredSize.Height, i < least.Length ? least[i] : 0);

    protected override Size MeasureOverride(Size room)
    {
        double wide = 0, tall = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(room.Width, double.PositiveInfinity));
            wide = Math.Max(wide, InternalChildren[i].DesiredSize.Width);
            tall += Tall(i);
        }
        return new Size(wide, tall);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double y = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(0, y, size.Width, Tall(i)));
            y += Tall(i);
        }
        return size;
    }
}
