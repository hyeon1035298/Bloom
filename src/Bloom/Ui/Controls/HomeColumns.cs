using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// Plates, rules and the blocks of the solved page. This panel also draws the drawer's small pictures.
internal sealed partial class HomeColumns : Panel
{
    public const double ColumnMin = 360; // the sample width in a picture of a single block
    public bool Whole { get; set; } = true; // the last slice of rows has arrived

    // Older homes used one, two or three columns. Read the saved proportions once, at conversion.
    private static double[] Even(int count) => [.. Enumerable.Range(1, count - 1).Select(i => (double)i / count)];

    public static double[] Sane(IReadOnlyList<double>? cuts, int count)
    {
        if (cuts is null || cuts.Count != count - 1) return Even(count);
        double last = 0;
        foreach (double c in cuts)
        {
            if (!double.IsFinite(c) || c <= last || c >= 1) return Even(count);
            last = c;
        }
        return cuts.ToArray();
    }

    private static readonly DependencyProperty ApartProperty = DependencyProperty.RegisterAttached("Apart", typeof(bool?), typeof(HomeColumns),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    private static bool? GetApart(UIElement e) => (bool?)e.GetValue(ApartProperty);
    public static void SetApart(UIElement e, bool? apart) => e.SetValue(ApartProperty, apart);

    private readonly List<SmoothBorder> plates = [];
    private Rect allPlates = Rect.Empty;
    private readonly HomePlateLines lines = new();
    private readonly Dictionary<UIElement, bool> shares = [];

    public HomeColumns() => AddVisualChild(lines);

    protected override int VisualChildrenCount => plates.Count + 1 + base.VisualChildrenCount;
    protected override Visual GetVisualChild(int index) => index < plates.Count ? plates[index]
        : index == plates.Count ? lines : base.GetVisualChild(index - plates.Count - 1);

    public CornerRadius CornersOf(FrameworkElement block) => HomePlate.Corners(PlaceOf(block), allPlates);

    public bool? Shares(UIElement block) => shares.TryGetValue(block, out bool on) ? on : null;

    protected override Size MeasureOverride(Size availableSize) => Sheet is { } sheet ? MeasurePage(sheet, availableSize) : default;
    protected override Size ArrangeOverride(Size finalSize) => Sheet is { } sheet ? ArrangePage(sheet, finalSize) : finalSize;
}
