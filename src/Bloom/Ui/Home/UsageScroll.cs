using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// Measure against the body before scrolling gives the page unlimited height.
/// The home itself may still be waiting for a refresh after a window resize.
internal sealed class UsageScroll : ScrollViewer
{
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        // A scrolling replacement can leave the viewport's desired size unchanged.
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Content is FrameworkElement page && double.IsFinite(constraint.Height))
        {
            double y = HomeGrid.Inset(constraint.Height);
            var margin = new Thickness(HomePlate.FrameSide, y, HomePlate.FrameSide, y);
            if (page.Margin != margin) page.Margin = margin;
        }
        return base.MeasureOverride(constraint);
    }
}
