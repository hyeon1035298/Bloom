using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// A whole picture with the smooth corners cards have (a Border's corners do not cut what is inside it), as large as its
/// place lets it be in its own proportions.
internal sealed class RoundImage : Image
{
    private readonly Func<CornerRadius> role;

    /// `role`: the corner a Radii role gives it, worked out as it is laid out.
    public RoundImage(ImageSource? picture, Func<CornerRadius> role)
    {
        this.role = role;
        Source = picture;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    /// The size it is laid out by, and never past, whatever is in it: a picture that comes and goes, or is decoded
    /// smaller, moves nothing. Null = the picture's own.
    public Size? Own { get; init; }

    protected override Size MeasureOverride(Size constraint) => Own is { } own ? Fit(own, constraint) : base.MeasureOverride(constraint);

    protected override Size ArrangeOverride(Size arrangeSize) => Own is { } own ? Fit(own, arrangeSize) : base.ArrangeOverride(arrangeSize);

    private static Size Fit(Size own, Size room)
    {
        double part = Math.Min(1, Math.Min(room.Width / own.Width, room.Height / own.Height));
        return new Size(own.Width * part, own.Height * part);
    }

    protected override Geometry GetLayoutClip(Size layoutSlotSize) => SmoothBorder.Shape(new Rect(RenderSize), role());
}
