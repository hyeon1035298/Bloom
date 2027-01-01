using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The sign on the player's filled key: a solid arrow, or two solid bars while the song plays. Drawn, as the icon font of an
/// older Windows has no solid ones, and the arrow's weight and not its box lies in the middle.
internal sealed class PlayMark : FrameworkElement
{
    /// Parts of the sign's side: a bar's width and the room between two, the arrow's length, and how round the corners are.
    private const double Bar = 0.29, Gap = 0.24, Long = 0.84, Round = 0.16;

    private Brush ink = Brushes.Transparent;
    private bool playing;

    public PlayMark() => IsHitTestVisible = false;

    public Brush Ink
    {
        set
        {
            if (ReferenceEquals(value, ink)) return;
            ink = value;
            InvalidateVisual();
        }
    }

    public bool Playing
    {
        set
        {
            if (value == playing) return;
            playing = value;
            InvalidateVisual();
        }
    }

    public double Side
    {
        set => Width = Height = value;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double side = ActualWidth, round = side * Round;
        if (playing)
        {
            double left = side * (1 - 2 * Bar - Gap) / 2;
            foreach (double x in new[] { left, left + side * (Bar + Gap) })
                drawingContext.DrawRoundedRectangle(ink, null, new Rect(x, 0, side * Bar, side), round / 2, round / 2);
            return;
        }
        // the pen that rounds the corners reaches half its width past the lines; a third of an arrow's length from its back is its middle
        double inset = round / 2, back = side / 2 - side * Long / 3;
        var arrow = new StreamGeometry();
        using (var c = arrow.Open())
        {
            c.BeginFigure(new Point(back + inset, inset), true, true);
            c.LineTo(new Point(back + side * Long - inset, side / 2), true, false);
            c.LineTo(new Point(back + inset, side - inset), true, false);
        }
        arrow.Freeze();
        drawingContext.DrawGeometry(ink, new Pen(ink, round) { LineJoin = PenLineJoin.Round }, arrow);
    }
}
