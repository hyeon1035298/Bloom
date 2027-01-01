using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The kinds of tokens after one another on one bar, each as long as its part of the whole, with a gap between two; what they
/// leave of it is empty. Its words are the rows under it (TokenSheet).
internal sealed class TokenMeter : FrameworkElement, IStyled
{
    public const double High = 8;

    /// Between two kinds, and the least one with any tokens takes with that gap.
    private const double Gap = 2, Least = 4;

    private double[] parts = [];

    public TokenMeter() => IsHitTestVisible = false;

    /// The part of the whole each kind is, 0…1 and 1 together at the most.
    public double[] Parts
    {
        get => parts;
        set
        {
            parts = value;
            InvalidateVisual();
        }
    }

    public void Restyle() => InvalidateVisual();

    /// How long each of `parts` is on a bar `wide` long: none that is anything is lost, and what that adds the longest gives.
    internal static double[] Lengths(double[] parts, double wide)
    {
        double[] along = [.. parts.Select(p => p <= 0 ? 0 : Math.Max(Least, p * wide))];
        double over = along.Sum() - wide;
        if (over > 0) along[Array.IndexOf(along, along.Max())] -= over;
        return along;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double wide = ActualWidth, high = ActualHeight;
        if (wide <= Least * parts.Length || high <= 0) return;
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale * Shots.Scale;
        double On(double x) => Math.Round(x * pixels) / pixels;
        var ends = new RectangleGeometry(new Rect(0, 0, wide, high), high / 2, high / 2);
        ends.Freeze();
        drawingContext.PushClip(ends);
        double x = 0;
        void Fill(Brush ink, double see, double to)
        {
            double left = x > 0 ? On(x + Gap / 2) : 0, right = to < wide ? On(to - Gap / 2) : wide;
            if (right > left)
            {
                drawingContext.PushOpacity(see);
                drawingContext.DrawRectangle(ink, null, new Rect(left, 0, right - left, high));
                drawingContext.Pop();
            }
            x = to;
        }
        var along = Lengths(parts, wide);
        for (int i = 0; i < along.Length; i++)
        {
            if (along[i] <= 0) continue;
            var (ink, see) = Shade(i);
            Fill(ink, see, wide - x - along[i] < Gap ? wide : x + along[i]);
        }
        if (x < wide) Fill(Theme.P.Track, 1, wide);
        drawingContext.Pop();
    }

    /// The accent, fainter for each kind after the first, over whatever the block lies on. Where Windows gives the colours
    /// nothing is faint: two of its own take turns, and the order and the words tell the rest.
    private static (Brush Ink, double See) Shade(int kind) =>
        Theme.P.ContrastTheme ? (kind % 2 == 0 ? Theme.P.Accent : Theme.P.Text, 1) :
        UiStyle.Lit ? (Theme.P.Text, kind switch { 0 => 1, 1 => .76, 2 => .53, _ => .32 }) :
        (Theme.P.Accent, kind switch { 0 => 1, 1 => 0.69, 2 => 0.46, _ => 0.25 });

    /// The colour of a kind beside its name.
    public static FrameworkElement Swatch(int kind)
    {
        var (ink, see) = Shade(kind);
        return new Border { Background = ink, Opacity = see, CornerRadius = new CornerRadius(2), IsHitTestVisible = false };
    }
}
