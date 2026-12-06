using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// Where a design lands in the output: the matrix from the design's points to output pixels (centre the hardware's
/// bounds, turn a handheld on its side when asked, scale uniformly so the padded device is `OutputWidth` wide), the
/// output size and the screen's rectangle in output pixels.
internal sealed class FrameLayout
{
    /// A handheld turned on its side turns this far (counter-clockwise): the camera ends up on top for a tablet, on the left for a phone.
    public const double LandscapeAngle = -90;

    public Matrix ToOutput { get; }

    public int Width { get; }

    public int Height { get; }

    /// Whether the hardware is turned (the picture is turned back by the same angle to stay upright).
    public bool Turned { get; }

    public Rect ScreenOut { get; }

    /// Output pixels per point of the design.
    public double Scale { get; }

    public FrameLayout(FrameDesign design, DeviceSpec spec, bool landscape, FrameOptions options)
    {
        Turned = landscape && spec.CanRotate;
        Rect bounds = design.Silhouette.Bounds;
        double turnedW = Turned ? bounds.Height : bounds.Width, turnedH = Turned ? bounds.Width : bounds.Height;
        double pad = Math.Max(0, options.Padding) * turnedW;
        Width = Math.Max(1, options.OutputWidth);
        Scale = Width / (turnedW + 2 * pad);
        Height = Math.Max(1, (int)Math.Ceiling((turnedH + 2 * pad) * Scale));

        var m = Matrix.Identity;
        m.Translate(-(bounds.Left + bounds.Width / 2), -(bounds.Top + bounds.Height / 2));
        if (Turned) m.Rotate(LandscapeAngle);
        m.Scale(Scale, Scale);
        m.Translate(Width / 2.0, Height / 2.0);
        ToOutput = m;
        ScreenOut = Rect.Transform(design.Screen, m);
    }

    /// The screen's size as the viewer sees it, upright, in design points.
    public Size ScreenBox(DeviceSpec spec) => Turned ? new Size(spec.ScreenHeight, spec.ScreenWidth) : new Size(spec.ScreenWidth, spec.ScreenHeight);
}
