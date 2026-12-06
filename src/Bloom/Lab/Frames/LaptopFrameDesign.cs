using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// A laptop from the front: lid (metal rim, glass, bezel, screen with its notch or capsule) above a base slab that is
/// wider than the lid. Proportions are the skill's point table.
internal sealed class LaptopFrameDesign : FrameDesign
{
    /// The lid's hinge-side (bottom) corners and the glass's, tighter than the top ones.
    private const double HingeLidCorner = 6;

    private const double HingeGlassCorner = 3;

    /// How far the base's top edge hides behind the lid.
    private const double BaseTuck = 3;

    private const double BaseTopCorner = 4;
    private const double BaseBottomCornerFraction = 0.6;
    private const double ThumbWidth = 220;
    private const double ThumbDepth = 12;
    private const double RimWidth = 1.4;
    private const double ContourWidth = 0.9;

    private static readonly Color LensColor = Color.FromRgb(0x16, 0x1B, 0x2C);

    private readonly DeviceLaptop hw;
    private readonly Geometry lid;
    private readonly Geometry glass;
    private readonly Geometry baseSlab;
    private readonly Rect baseBox;
    private readonly double lidWidth;
    private readonly double lidHeight;

    public LaptopFrameDesign(DeviceSpec spec)
    {
        hw = spec.Laptop ?? throw new ArgumentException("no laptop hardware", nameof(spec));
        lidWidth = spec.ScreenWidth + 2 * (hw.BezelSide + hw.Edge);
        lidHeight = spec.ScreenHeight + hw.BezelTop + hw.BezelBottom + 2 * hw.Edge;
        lid = FrameOutline.ToGeometry(FrameOutline.RoundedRect(new Rect(0, 0, lidWidth, lidHeight), FrameCorner.Round(hw.LidCorner), FrameCorner.Round(HingeLidCorner)));
        glass = FrameOutline.ToGeometry(FrameOutline.RoundedRect(
            new Rect(hw.Edge, hw.Edge, lidWidth - 2 * hw.Edge, lidHeight - 2 * hw.Edge),
            FrameCorner.Round(hw.LidCorner - hw.Edge), FrameCorner.Round(HingeGlassCorner)));
        Screen = new Rect(hw.Edge + hw.BezelSide, hw.Edge + hw.BezelTop, spec.ScreenWidth, spec.ScreenHeight);
        ScreenOutline = FrameOutline.ToGeometry(FrameOutline.RoundedRect(Screen, FrameCorner.Round(hw.ScreenTopCorner), FrameCorner.Round(hw.ScreenBottomCorner)));
        baseBox = new Rect(-hw.BaseOverhang, lidHeight - BaseTuck, lidWidth + 2 * hw.BaseOverhang, hw.BaseHeight + BaseTuck);
        baseSlab = FrameOutline.ToGeometry(FrameOutline.RoundedRect(baseBox, FrameCorner.Round(BaseTopCorner), FrameCorner.Squircle(hw.BaseHeight * BaseBottomCornerFraction)));
        Silhouette = FrameOutline.Union([lid, baseSlab]);
    }

    public override Rect Screen { get; }

    public override Geometry ScreenOutline { get; }

    public override Geometry Silhouette { get; }

    public override void DrawBody(DrawingContext dc, FrameOptions options)
    {
        dc.DrawGeometry(FramePaint.MetalDown(hw.Finish, baseBox), FramePaint.Contour(ContourWidth), baseSlab);
        dc.DrawGeometry(null, FramePaint.Rim(RimWidth), baseSlab);
        double cx = lidWidth / 2;
        var thumb = new Rect(cx - ThumbWidth / 2, lidHeight - ThumbDepth, ThumbWidth, ThumbDepth * 2);
        var shade = FramePaint.Gradient(thumb.TopLeft, new Point(thumb.Left, thumb.Top + ThumbDepth * 2),
            (0, FramePaint.WithAlpha(hw.Finish.Dark, 0.9)), (1, FramePaint.WithAlpha(hw.Finish.Light, 0.0)));
        dc.DrawEllipse(shade, null, new Point(cx, lidHeight - BaseTuck), ThumbWidth / 2, ThumbDepth);

        dc.DrawGeometry(FramePaint.Metal(hw.Finish, lid.Bounds), FramePaint.Contour(ContourWidth), lid);
        dc.DrawGeometry(null, FramePaint.Rim(RimWidth), lid);
        dc.DrawGeometry(FramePaint.Solid(FramePaint.Glass), null, glass);
    }

    public override void DrawCutouts(DrawingContext dc, FrameOptions options)
    {
        var n = hw.Notch;
        var rect = new Rect(Screen.Left + (Screen.Width - n.Width) / 2, Screen.Top + n.Top, n.Width, n.Height);
        var shape = n.Top > 0
            ? FrameOutline.RoundedRect(rect, FrameCorner.Round(n.Height / 2))
            : FrameOutline.RoundedRect(rect, FrameCorner.Square, FrameCorner.Round(n.BottomRadius));
        dc.DrawGeometry(FramePaint.Solid(FramePaint.Cutout), null, FrameOutline.ToGeometry(shape));
        if (n.Dot > 0)
            dc.DrawEllipse(FramePaint.Solid(LensColor), null, new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2), n.Dot / 2, n.Dot / 2);
    }
}
