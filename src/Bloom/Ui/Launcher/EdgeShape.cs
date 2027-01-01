using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The piece PastChats is drawn as: it grows out of the edge at its left (the window's, or the open sidebar's), a concave
/// corner above and below making it one with the edge, and goes from a small tab to a panel as Grown goes from 0 to 1.
/// Only the drawing changes with it, never the layout, so a frame of the growth costs one fill and its lines. The mouse
/// finds it by its shape.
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

    /// How much of a ground of its own it has. 1: all of it, at the window's edge, where there is nothing it could be a part
    /// of. 0: none, beside the sidebar, whose Surface it has. In between while the sidebar slides.
    public double Ground
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    } = 1;

    /// The colour of the sidebar beside it; null where that is seen through, and the page is cut away under the shape
    /// (Hollow) for the same to show here.
    public Brush? Surface
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            field = value;
            InvalidateVisual();
        }
    }

    /// The shape grew or shrank (what is on it is cut to it).
    public Action? Reshaped;

    private Geometry? path, hollow;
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
        path = Outline(0);
        hollow = null;
        pathFor = RenderSize;
        return path;
    }

    /// What is cut away under it: its shape, and as much before the edge, so that nothing of a line on the edge stays. The
    /// same object until the shape changes.
    public Geometry Hollow
    {
        get
        {
            Path();
            return hollow ??= Outline(-Cove);
        }
    }

    /// The shape, its open side at `from` (0: the edge).
    private StreamGeometry Outline(double from)
    {
        var r = Body;
        double round = Between(TabRadius, PanelRadius);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            // open at the edge: the line follows the free side alone, the fill closes itself
            c.BeginFigure(new Point(from, r.Top - Cove), true, false);
            if (from != 0) c.LineTo(new Point(0, r.Top - Cove), false, false);
            c.ArcTo(new Point(Cove, r.Top), new Size(Cove, Cove), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(r.Right - round, r.Top), true, true);
            c.ArcTo(new Point(r.Right, r.Top + round), new Size(round, round), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(r.Right, r.Bottom - round), true, true);
            c.ArcTo(new Point(r.Right - round, r.Bottom), new Size(round, round), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(Cove, r.Bottom), true, true);
            c.ArcTo(new Point(0, r.Bottom + Cove), new Size(Cove, Cove), 0, false, SweepDirection.Counterclockwise, true, true);
            if (from != 0) c.LineTo(new Point(from, r.Bottom + Cove), false, false);
        }
        g.Freeze();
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
        if (Ground < 1 && Surface is { } side) dc.DrawGeometry(side, null, shape);
        if (Ground > 0)
        {
            if (Ground < 1) dc.PushOpacity(Ground);
            dc.DrawGeometry(Theme.P.Dock, null, shape);
            if (Ground < 1) dc.Pop();
        }
        if (lit && Grown == 0) dc.DrawGeometry(Theme.P.Hover, null, shape);
        dc.DrawGeometry(null, new Pen(Theme.P.DockLine, LineWidth), shape);
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        Path().FillContains(hit.HitPoint) ? new PointHitTestResult(this, hit.HitPoint) : null;
}
