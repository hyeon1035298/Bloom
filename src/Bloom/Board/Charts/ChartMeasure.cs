using System;

namespace Bloom.Board.Charts;

/// The text-width function a layout is given: it must return the width in device-independent pixels of one line.
internal static class ChartMeasure
{
    /// `measure` made safe: empty text is 0 wide and a width that is not a finite number of 0 or more counts as 0.
    public static Func<string, double> Guard(Func<string, double> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return text =>
        {
            if (string.IsNullOrEmpty(text)) return 0;
            double w = measure(text);
            return double.IsFinite(w) && w >= 0 ? ChartGeometry.Clean(w) : 0;
        };
    }
}
