using System;
using System.Windows;

namespace Bloom.Ui;

/// Puts words, figures and marks on the lines of a home block by the middle of the line (`middle`), which is what blocks
/// beside each other have in common, whatever the size of what stands on it.
internal static class OnLine
{
    /// A figure from this size on hangs out to the left by a part of its size, as the room its first digit brings along would
    /// set it in from the words under it.
    private const double HangsFrom = 26, Hangs = 0.05;

    /// With no more width than `wide`: longer words end in an ellipsis.
    public static void Fit(UIElement piece, double wide) => piece.Measure(new Size(Math.Max(0, wide), double.PositiveInfinity));

    /// From `x` on.
    public static void Start(UIElement piece, double x, double middle) => piece.Arrange(new Rect(new Point(x, middle - piece.DesiredSize.Height / 2), piece.DesiredSize));

    /// Up to `right`.
    public static void End(UIElement piece, double right, double middle) => Start(piece, right - piece.DesiredSize.Width, middle);

    /// About `at`.
    public static void Centre(UIElement piece, double at, double middle) => Start(piece, at - piece.DesiredSize.Width / 2, middle);

    /// A figure of `size` from `x` on.
    public static void Number(UIElement figure, double x, double middle, double size) => Start(figure, size < HangsFrom ? x : x - Hangs * size, middle);
}
