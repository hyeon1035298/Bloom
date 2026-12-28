using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The piece PastChats is drawn as: it grows out of the window's left edge, a concave corner above and below making it
/// one with the edge, and goes from a small tab to a panel as Grown goes from 0 to 1. Only the drawing changes with it,
/// never the layout, so a frame of the growth costs one fill and its lines. The mouse finds it by its shape.
internal sealed class EdgeShape : FrameworkElement
{
    /// The tab, the panel's width, and how far the panel's middle is above the tab's.
    public const double TabWidth = 34, TabHeight = 108, PanelWidth = 356;
    public const double Rise = 8;

    /// The concave corners at the edge; the round ones of the tab, and of the panel.
    public const double Cove = 16;
    private static double TabRadius => TabWidth / 2;
    private static double PanelRadius => Radii.Panel.TopRight;

    private const double LineWidth = 0.7;

    public static readonly DependencyProperty GrownProperty = DependencyProperty.Register(nameof(Grown), typeof(double), typeof(EdgeShape),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((EdgeShape)d).Changed()));

    /// 0: the tab, 1: the panel.
    public double Grown
    {
        get => (double)GetValue(GrownProperty);
        set => SetValue(GrownProperty, value);
    }

    /// The panel's height, for the rows it has now.
    public double PanelHeight { get; set; }

    /// Lit under the pointer, while it is the tab.
    public bool Lit
    {
        set
        {
            if (lit == value) return;
            lit = value;
            InvalidateVisual();
        }
    }

    private bool lit;

    /// The shape grew or shrank (what is on it is cut to it).
    public Action? Reshaped;

    private Geometry? path;
    private Size pathFor;

    /// Another theme or style: its colours, and the shape in its measures.
    public void Repaint()
    {
        path = null;
        InvalidateVisual();
    }

    private void Changed()
    {
        path = null;
        Reshaped?.Invoke();
    }

    /// The height that holds the panel with its concave corners, the tab in its middle.
    public static double Room(double panelHeight) => panelHeight + 2 * (Cove + Rise);

    /// Where the shape's body is now, without the concave corners.
    public Rect Body
    {
        get
        {
            double height = Between(TabHeight, PanelHeight), middle = ActualHeight / 2 - Between(0, Rise);
            return new Rect(0, middle - height / 2, Between(TabWidth, PanelWidth), height);
        }
    }

    private double Between(double tab, double panel) => tab + (panel - tab) * Grown;

    private Geometry Path()
    {
        if (path is not null && pathFor == RenderSize) return path;
        var r = Body;
        double round = Between(TabRadius, PanelRadius);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            // open at the window's edge: the line follows the free side alone, the fill closes itself
            c.BeginFigure(new Point(0, r.Top - Cove), true, false);
            c.ArcTo(new Point(Cove, r.Top), new Size(Cove, Cove), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(r.Right - round, r.Top), true, true);
            c.ArcTo(new Point(r.Right, r.Top + round), new Size(round, round), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(r.Right, r.Bottom - round), true, true);
            c.ArcTo(new Point(r.Right - round, r.Bottom), new Size(round, round), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(Cove, r.Bottom), true, true);
            c.ArcTo(new Point(0, r.Bottom + Cove), new Size(Cove, Cove), 0, false, SweepDirection.Counterclockwise, true, true);
        }
        g.Freeze();
        path = g;
        pathFor = RenderSize;
        return g;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != RenderSize) path = null;
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var shape = Path();
        dc.DrawGeometry(Theme.P.Dock, null, shape);
        if (lit && Grown == 0) dc.DrawGeometry(Theme.P.Hover, null, shape);
        dc.DrawGeometry(null, new Pen(Theme.P.DockLine, LineWidth), shape);
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        Path().FillContains(hit.HitPoint) ? new PointHitTestResult(this, hit.HitPoint) : null;
}
