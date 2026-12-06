using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// Phones, tablets and watches from the skill's millimetre tables: millimetres are scaled to points by
/// screen width / active display width, the screen is centred in the active area, the glass and (when the display has
/// no published corner) the screen outline are the case outline pulled in.
internal sealed class HandheldFrameDesign : FrameDesign
{
    /// How far a button reaches under the case, so it joins it with no seam.
    private const double ButtonTuckMm = 0.5;

    private const double ButtonCornerFraction = 0.3;
    private const double RimMm = 0.2;
    private const double ContourMm = 0.12;
    private const double KnurlSpacingMm = 0.75;
    private const double KnurlMm = 0.14;
    private const double LensOffsetFraction = 0.8;
    private const double LensRadiusFraction = 0.2;

    private static readonly Color LensColor = Color.FromRgb(0x16, 0x1B, 0x2C);
    private static readonly Color LensGlint = Color.FromArgb(150, 120, 140, 200);
    private static readonly Color BezelRing = Color.FromArgb(70, 120, 124, 140);

    private readonly DeviceHandheld hw;
    private readonly double k;
    private readonly Geometry caseGeometry;
    private readonly Geometry glassGeometry;
    private readonly List<(Rect Rect, DeviceButton Button)> buttons = [];

    public HandheldFrameDesign(DeviceSpec spec)
    {
        hw = spec.Handheld ?? throw new ArgumentException("no handheld hardware", nameof(spec));
        k = spec.ScreenWidth / hw.ActiveWidth;
        double caseW = hw.CaseWidth * k, caseH = hw.CaseHeight * k;
        var caseBox = new Rect(0, 0, caseW, caseH);
        var caseOutline = FrameOutline.RoundedRect(caseBox, hw.CaseCorner.Scaled(k));
        caseGeometry = FrameOutline.ToGeometry(caseOutline);
        glassGeometry = FrameOutline.ToGeometry(FrameOutline.Inset(caseOutline, hw.GlassInset * k));

        Screen = new Rect((caseW - spec.ScreenWidth) / 2, (caseH - spec.ScreenHeight) / 2, spec.ScreenWidth, spec.ScreenHeight);
        double activeInset = ((caseW - hw.ActiveWidth * k) + (caseH - hw.ActiveHeight * k)) / 4;
        var screenOutline = hw.ScreenCorner is { } corner
            ? FrameOutline.RoundedRect(Screen, corner.Scaled(k))
            : FrameOutline.FitTo(FrameOutline.Inset(caseOutline, activeInset), Screen);
        ScreenOutline = FrameOutline.ToGeometry(screenOutline);

        var parts = new List<Geometry> { caseGeometry };
        foreach (var b in hw.Buttons)
        {
            var rect = ButtonRect(b, caseW);
            buttons.Add((rect, b));
            parts.Add(new RectangleGeometry(rect));
        }
        Silhouette = FrameOutline.Union(parts);
    }

    public override Rect Screen { get; }

    public override Geometry ScreenOutline { get; }

    public override Geometry Silhouette { get; }

    private Rect ButtonRect(DeviceButton b, double caseW)
    {
        double len = b.Length * k, reach = b.Protrusion * k, tuck = ButtonTuckMm * k, mid = b.Centre * k;
        return b.Side switch
        {
            DeviceButtonSide.Left => new Rect(-reach, mid - len / 2, reach + tuck, len),
            DeviceButtonSide.Right => new Rect(caseW - tuck, mid - len / 2, reach + tuck, len),
            _ => new Rect(mid - len / 2, -reach, len, reach + tuck),
        };
    }

    public override void DrawBody(DrawingContext dc, FrameOptions options)
    {
        foreach (var (rect, button) in buttons) DrawButton(dc, rect, button);

        Rect box = caseGeometry.Bounds;
        dc.DrawGeometry(FramePaint.Metal(hw.Finish, box), FramePaint.Contour(ContourMm * k), caseGeometry);
        dc.DrawGeometry(null, FramePaint.Rim(RimMm * k), caseGeometry);
        dc.DrawGeometry(FramePaint.Solid(FramePaint.Glass), null, glassGeometry);
        dc.DrawGeometry(null, FramePaint.Line(Color.FromArgb(40, 255, 255, 255), ContourMm * k), glassGeometry);
    }

    private void DrawButton(DrawingContext dc, Rect rect, DeviceButton b)
    {
        double radius = Math.Min(rect.Width, rect.Height) * ButtonCornerFraction;
        dc.DrawRoundedRectangle(FramePaint.Metal(hw.Finish, rect), FramePaint.Contour(ContourMm * k, 0.4), rect, radius, radius);
        if (!b.Knurled) return;
        var ridge = FramePaint.Line(Color.FromArgb(90, 0, 0, 0), KnurlMm * k);
        double step = KnurlSpacingMm * k;
        double x0 = rect.Left + ButtonTuckMm * k, x1 = rect.Right - radius * 0.5;
        for (double y = rect.Top + step; y < rect.Bottom - step * 0.5; y += step) dc.DrawLine(ridge, new Point(x0, y), new Point(x1, y));
    }

    public override void DrawCutouts(DrawingContext dc, FrameOptions options)
    {
        if (hw.Cutout is not { } c) return;
        double w = c.Width * k, h = c.Height * k, cx = c.CentreX * k, cy = c.CentreY * k;
        var rect = new Rect(cx - w / 2, cy - h / 2, w, h);
        if (c.Lens)
        {
            dc.DrawRoundedRectangle(FramePaint.Solid(FramePaint.Cutout), null, rect, h / 2, h / 2);
            var lens = new Point(rect.Right - h * LensOffsetFraction, cy);
            double r = h * LensRadiusFraction;
            dc.DrawEllipse(FramePaint.Solid(LensColor), null, lens, r, r);
            dc.DrawEllipse(FramePaint.Solid(LensGlint), null, new Point(lens.X - r * 0.3, lens.Y - r * 0.3), r * 0.28, r * 0.28);
        }
        else
        {
            dc.DrawEllipse(FramePaint.Solid(FramePaint.Cutout), FramePaint.Line(BezelRing, ContourMm * k), new Point(cx, cy), w / 2, h / 2);
            dc.DrawEllipse(FramePaint.Solid(LensColor), null, new Point(cx, cy), w * 0.22, h * 0.22);
        }
    }
}
