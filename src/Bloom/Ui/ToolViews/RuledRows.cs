using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Rows on one sheet with a hairline between each and the one under it, `inset` from both sides. With `most` over 1 they
/// stand in as many equal columns as are at least `least` wide. The lines are the panel's own drawing: its children are the
/// rows alone, in the keyboard's order.
internal sealed class RuledRows(double inset, int most = 1, double least = 0) : Panel
{
    private const double Thick = 1, Between = 24;

    private int across = 1;

    /// A hairline on its own, between two parts of a tool.
    public static Border Line(Thickness margin) => new() { Height = Thick, Background = Theme.P.Rule, Margin = margin, IsHitTestVisible = false };

    private UIElement[] Rows => [.. InternalChildren.Cast<UIElement>().Where(row => row.Visibility != Visibility.Collapsed)];

    /// How many columns there is room for.
    internal static int Across(double width, int most, double least) =>
        most <= 1 || double.IsInfinity(width) ? 1 : Math.Clamp((int)((width + Between) / (least + Between)), 1, most);

    private double Cell(double width) => Math.Max(0, (width - (across - 1) * Between) / across);

    protected override Size MeasureOverride(Size availableSize)
    {
        across = Across(availableSize.Width, most, least);
        var room = new Size(double.IsInfinity(availableSize.Width) ? availableSize.Width : Cell(availableSize.Width), double.PositiveInfinity);
        double wide = 0, high = 0;
        foreach (var line in Rows.Chunk(across))
        {
            foreach (var row in line) row.Measure(room);
            wide = Math.Max(wide, line.Max(row => row.DesiredSize.Width));
            high += (high > 0 ? Thick : 0) + line.Max(row => row.DesiredSize.Height);
        }
        InvalidateVisual(); // the lines follow the rows, whose places can change in a box of the same size
        return new Size(double.IsInfinity(availableSize.Width) ? wide : availableSize.Width, high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double cell = Cell(finalSize.Width), y = 0;
        foreach (var line in Rows.Chunk(across))
        {
            double high = line.Max(row => row.DesiredSize.Height);
            for (int i = 0; i < line.Length; i++) line[i].Arrange(new Rect(i * (cell + Between), y, cell, high));
            y += high + Thick;
        }
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double cell = Cell(ActualWidth), wide = cell - 2 * inset, y = 0;
        if (wide <= 0) return;
        var lines = Rows.Chunk(across).ToArray();
        for (int i = 1; i < lines.Length; i++)
        {
            y += lines[i - 1].Max(row => row.DesiredSize.Height);
            dc.PushGuidelineSet(new GuidelineSet(null, [y, y + Thick]));
            for (int k = 0; k < lines[i].Length; k++) dc.DrawRectangle(Theme.P.Rule, null, new Rect(k * (cell + Between) + inset, y, wide, Thick));
            dc.Pop();
            y += Thick;
        }
    }
}
