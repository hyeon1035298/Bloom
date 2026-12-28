using System;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace Bloom.Ui;

/// Cards in equal columns: `most` of them side by side while each gets `least`, half as many in a narrower place, so that
/// their lines stay whole.
internal sealed class EvenGrid(int most, double least) : UniformGrid
{
    protected override Size MeasureOverride(Size constraint)
    {
        int columns = most;
        while (columns > 1 && constraint.Width < columns * least) columns /= 2;
        Columns = columns;
        return base.MeasureOverride(constraint);
    }
}
