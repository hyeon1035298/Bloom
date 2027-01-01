using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The floating block is on an adorner, not in the home it passes over. Sample only the
/// sibling home. A single live brush follows the grip; no desktop or bitmap is read on a move.
internal sealed class LiquidBevel : FrameworkElement
{
    private readonly VisualBrush scene;
    private readonly CornerRadius corners;
    private Point origin;

    public LiquidBevel(Visual source, CornerRadius corners)
    {
        this.corners = corners;
        IsHitTestVisible = false;
        scene = new VisualBrush(source)
        {
            AutoLayoutContent = false,
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
        };
        // The adorner is discarded on drop. End the brush's subscription to the live tree as well.
        Loaded += (_, _) =>
        {
            if (scene.Visual is null) return;
            Motion.Changed += Refresh;
            Theme.Changed += Restyle;
            Refresh();
        };
        Unloaded += (_, _) => Detach();
    }

    public void Detach()
    {
        Motion.Changed -= Refresh;
        Theme.Changed -= Restyle;
        Effect = null;
        scene.Visual = null;
    }

    private void Restyle()
    {
        Refresh();
        InvalidateVisual();
    }

    private void Refresh(object? sender = null, EventArgs? e = null)
    {
        if (scene.Visual is null || !UiStyle.Lit || !Motion.Moves || ActualWidth < 2 || ActualHeight < 2)
        {
            Effect = null;
            return;
        }
        var bend = Effect as Refraction ?? new Refraction();
        bend.Place(scene, RenderSize, corners);
        Effect = bend;
    }

    public void Follow(Point corner)
    {
        origin = corner;
        UpdateBox();
    }

    private void UpdateBox()
    {
        if (scene.Visual is not { } source || ActualWidth <= 0 || ActualHeight <= 0) return;
        var box = new Rect(origin + VisualTreeHelper.GetOffset(source), RenderSize);
        if (scene.Viewbox != box) scene.Viewbox = box;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Refresh();
        UpdateBox();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var box = new Rect(RenderSize);
        if (box.Width < 2 || box.Height < 2) return;
        var p = Theme.P;
        var shape = SmoothBorder.Shape(box, corners);
        // The middle is quiet under the lifted text. The lens bends only in the outer bevel;
        // the increasing enlargement toward its edge curves a line crossing it.
        dc.PushOpacity(.98);
        dc.DrawGeometry(p.Solid, null, shape);
        dc.Pop();
        dc.DrawGeometry(LiquidLight.Control(p.Dark), null, shape);
        var bevel = new Pen(LiquidLight.Rim(p.Dark), 1);
        dc.DrawGeometry(null, bevel, SmoothBorder.Shape(Rect.Inflate(box, -.5, -.5), corners, .5));
    }
}
