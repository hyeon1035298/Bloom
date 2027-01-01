using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A grid whose columns follow its own width: Fit is told the width before anything in the grid is measured, so that a
/// long content is laid out once for the columns it gets, not first for the ones it had.
internal sealed class FitGrid : Grid
{
    /// Sets the columns for a width.
    public Action<double>? Fit { get; set; }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!double.IsInfinity(constraint.Width)) Fit?.Invoke(constraint.Width);
        return base.MeasureOverride(constraint);
    }
}
