using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The mixer on the system view's sheet. While its row is the chosen one a plane lies under the volume of everything alone,
/// which is what Enter and the arrows act on, and the programs under it stay as they are.
internal sealed class MixerSheet : Panel
{
    /// From the sheet's sides to the rows, and from the first row's edges to its plane.
    private const double Side = 8, PlaneIn = 4;

    private readonly PcMixerView view;
    private readonly SmoothBorder plane = new() { Role = () => Radii.Row, Background = Brushes.Transparent, IsHitTestVisible = false };
    private double most = double.PositiveInfinity;

    public MixerSheet(PcMixerView view)
    {
        this.view = view;
        Background = Brushes.Transparent; // a press between the rows is the sheet's
        Children.Add(plane);
        Children.Add(view);
    }

    /// The most a row is high; a narrow sheet keeps to lower ones (MixerLines.Row).
    public double Most
    {
        set
        {
            if (value == most) return;
            most = value;
            InvalidateMeasure();
        }
    }

    public bool Chosen
    {
        set => plane.Background = value ? Theme.P.Selected : Brushes.Transparent;
    }

    private static double Inner(double width) => Math.Max(0, width - 2 * Side);

    private double Row(double width) => Math.Min(most, MixerLines.Row(Inner(width)));

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = availableSize.Width;
        // the view takes the height it is given: a row each with a hairline between, the words of an empty one have a row too
        int rows = Math.Max(2, view.Children.OfType<MixerRow>().Count());
        double high = rows * Row(wide) + rows - 1;
        plane.Measure(new Size(wide, high));
        view.Measure(new Size(Inner(wide), high));
        return new Size(wide, high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double wide = finalSize.Width;
        plane.Arrange(new Rect(PlaneIn, PlaneIn, Math.Max(0, wide - 2 * PlaneIn), Math.Max(0, Row(wide) - 2 * PlaneIn)));
        view.Arrange(new Rect(Side, 0, Inner(wide), finalSize.Height));
        return finalSize;
    }
}
