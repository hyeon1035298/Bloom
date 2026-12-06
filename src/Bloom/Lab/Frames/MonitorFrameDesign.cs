using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// A stand-mounted monitor from the front: aluminium case round black glass, a centred neck and a flat foot below.
internal sealed class MonitorFrameDesign : FrameDesign
{
    /// How far the neck reaches up behind the case, and how much it narrows towards the foot.
    private const double NeckHidden = 90;

    private const double NeckTaper = 14;
    private const double NeckFootOverlap = 8;
    private const double RimWidth = 1.4;
    private const double ContourWidth = 0.9;

    private static readonly Color LensColor = Color.FromRgb(0x16, 0x1B, 0x2C);

    private readonly DeviceMonitor hw;
    private readonly Geometry caseGeometry;
    private readonly Geometry glass;
    private readonly Geometry neck;
    private readonly Geometry foot;
    private readonly Rect neckBox;
    private readonly Rect footBox;
    private readonly double caseWidth;

    public MonitorFrameDesign(DeviceSpec spec)
    {
        hw = spec.Monitor ?? throw new ArgumentException("no monitor hardware", nameof(spec));
        double ring = hw.Bezel + hw.Edge;
        caseWidth = spec.ScreenWidth + 2 * ring;
        double caseHeight = spec.ScreenHeight + 2 * ring;
        var caseBox = new Rect(0, 0, caseWidth, caseHeight);
        caseGeometry = FrameOutline.ToGeometry(FrameOutline.RoundedRect(caseBox, FrameCorner.Round(hw.OuterCorner)));
        glass = FrameOutline.ToGeometry(FrameOutline.RoundedRect(
            new Rect(hw.Edge, hw.Edge, caseWidth - 2 * hw.Edge, caseHeight - 2 * hw.Edge), FrameCorner.Round(hw.OuterCorner - hw.Edge)));
        Screen = new Rect(ring, ring, spec.ScreenWidth, spec.ScreenHeight);
        ScreenOutline = FrameOutline.ToGeometry(FrameOutline.RoundedRect(Screen, FrameCorner.Round(hw.ScreenCorner)));

        double cx = caseWidth / 2, standBottom = caseHeight + hw.StandHeight;
        footBox = new Rect(cx - hw.StandWidth / 2, standBottom - hw.FootHeight, hw.StandWidth, hw.FootHeight);
        foot = FrameOutline.ToGeometry(FrameOutline.RoundedRect(footBox, FrameCorner.Round(hw.FootHeight / 2)));
        double top = caseHeight - NeckHidden, bottom = footBox.Top + NeckFootOverlap, half = hw.NeckWidth / 2;
        neckBox = new Rect(cx - half, top, hw.NeckWidth, bottom - top);
        neck = FrameOutline.ToGeometry(
            [new Point(cx - half, top), new Point(cx + half, top), new Point(cx + half - NeckTaper, bottom), new Point(cx - half + NeckTaper, bottom)]);
        Silhouette = FrameOutline.Union([caseGeometry, neck, foot]);
    }

    public override Rect Screen { get; }

    public override Geometry ScreenOutline { get; }

    public override Geometry Silhouette { get; }

    public override void DrawBody(DrawingContext dc, FrameOptions options)
    {
        dc.DrawGeometry(FramePaint.MetalAcross(hw.Finish, neckBox), FramePaint.Contour(ContourWidth), neck);
        dc.DrawGeometry(FramePaint.MetalDown(hw.Finish, footBox), FramePaint.Contour(ContourWidth), foot);
        dc.DrawGeometry(null, FramePaint.Rim(RimWidth), foot);
        dc.DrawGeometry(FramePaint.Metal(hw.Finish, caseGeometry.Bounds), FramePaint.Contour(ContourWidth), caseGeometry);
        dc.DrawGeometry(null, FramePaint.Rim(RimWidth), caseGeometry);
        dc.DrawGeometry(FramePaint.Solid(FramePaint.Glass), null, glass);
    }

    public override void DrawCutouts(DrawingContext dc, FrameOptions options)
    {
        double r = hw.CameraDiameter / 2;
        dc.DrawEllipse(FramePaint.Solid(LensColor), null, new Point(caseWidth / 2, hw.Edge + hw.Bezel / 2), r, r);
    }
}
