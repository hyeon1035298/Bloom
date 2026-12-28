using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The composer's chips share the available room. Short names stay whole, longer ones end in an ellipsis.
/// This includes a permission mode that has only words and no icon to fall back on.
internal sealed class ChipLine : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = 0, tall = 0;
        foreach (UIElement chip in InternalChildren)
        {
            chip.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            wide += chip.DesiredSize.Width;
            tall = Math.Max(tall, chip.DesiredSize.Height);
        }
        if (wide <= availableSize.Width) return new Size(wide, tall);
        Shorten(wide - availableSize.Width, availableSize.Height);
        return new Size(availableSize.Width, tall);
    }

    /// Takes `over` off the names on the chips.
    private void Shorten(double over, double height)
    {
        int count = InternalChildren.Count;
        var names = new List<double>(count);
        double all = 0;
        for (int i = 0; i < count; i++)
        {
            if (Words(InternalChildren[i]) is not { Wants: var wants }) continue;
            names.Add(wants);
            all += wants;
        }
        double most = Math.Floor(Most(names, all - over)); // whole, so that rounding to pixels adds up to no more than the line
        for (int i = 0; i < count; i++)
        {
            var chip = InternalChildren[i];
            if (Words(chip) is { Wants: var wants } && wants > most) chip.Measure(new Size(chip.DesiredSize.Width - wants + most, height));
        }
    }

    /// A chip on a plate has its words in it; one without is the words themselves.
    private static ChipContent? Words(UIElement chip) => chip as ChipContent ?? (chip as Border)?.Child as ChipContent;

    /// The widest a name may be so that names of these widths fit in `room` together: what a short one leaves of its
    /// share goes to the longer ones.
    internal static double Most(IReadOnlyCollection<double> names, double room)
    {
        room = Math.Max(0, room);
        double most = room / Math.Max(1, names.Count);
        for (int whole = 0; ;)
        {
            double left = room;
            int fit = 0;
            foreach (double name in names)
            {
                if (name > most) continue;
                left -= name;
                fit++;
            }
            if (fit == whole || fit == names.Count) return most;
            whole = fit;
            most = left / (names.Count - fit);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var chip = InternalChildren[i];
            double wide = chip.DesiredSize.Width;
            chip.Arrange(new Rect(x, 0, wide, finalSize.Height));
            x += wide;
        }
        return finalSize;
    }
}
