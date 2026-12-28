using System;
using System.Globalization;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Ocr;

/// One click, one disc. Its pen tip fills the disc, so the eraser also works away from the digit.
internal sealed class StepStroke : Stroke
{
    private readonly Geometry digits;

    public int Number { get; }

    public StepStroke(Point at, DrawingAttributes pen, int number)
        : base(new StylusPointCollection(new[] { at }))
    {
        Number = number;
        double size = 20 + pen.Width * 2;
        var face = new Typeface(Theme.Sans, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, face, size * 0.56, Brushes.Transparent, 1);
        digits = text.BuildGeometry(default);
        digits.Freeze();
        double diameter = Math.Max(size, digits.Bounds.Width + size * 0.32);
        DrawingAttributes = new DrawingAttributes { Color = pen.Color, Width = diameter, Height = diameter, IgnorePressure = true };
    }

    protected override void DrawCore(DrawingContext drawingContext, DrawingAttributes drawingAttributes)
    {
        var center = StylusPoints[0].ToPoint();
        var color = drawingAttributes.Color;
        drawingContext.DrawEllipse(DrawTheme.Brush(color), null, center, drawingAttributes.Width / 2, drawingAttributes.Height / 2);
        // Centre the ink, not the line box, at any capture scale.
        var b = digits.Bounds;
        drawingContext.PushTransform(new TranslateTransform(center.X - b.X - b.Width / 2, center.Y - b.Y - b.Height / 2));
        drawingContext.DrawGeometry(DrawTheme.Brush(Palette.InkOn(color, dark: true)), null, digits);
        drawingContext.Pop();
    }
}
