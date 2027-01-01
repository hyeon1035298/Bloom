using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// Second words start at the column's tab. If the time or the selected row's buttons leave too little of the
/// second word to read, give its room back to the title instead.
internal sealed class DayWords : Panel
{
    private const double Least = 44, Gap = 12;
    private readonly double start;

    public DayWords(TextBlock name, TextBlock after, double tab)
    {
        start = tab;
        Children.Add(name);
        Children.Add(after);
    }

    private double At(double width) => width - start >= Least ? start : width;

    protected override Size MeasureOverride(Size available)
    {
        double tab = At(available.Width);
        double left = tab < available.Width ? tab - Gap : tab;
        Children[0].Measure(new Size(Math.Max(0, left), available.Height));
        Children[1].Measure(new Size(available.Width - tab, available.Height));
        return new Size(double.IsFinite(available.Width) ? available.Width : tab + Children[1].DesiredSize.Width,
            Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        double tab = At(final.Width);
        Children[0].Arrange(new Rect(0, 0, tab < final.Width ? Math.Max(0, tab - Gap) : tab, final.Height));
        Children[1].Arrange(new Rect(tab, 0, final.Width - tab, final.Height));
        return final;
    }
}
