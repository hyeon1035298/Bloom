using System.Windows;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The small picture of a place a window can go: a screen with the part it takes filled, two screens for the next one,
/// or the place's glyph where a part of a screen can't show it.
internal sealed class PlacePicture(Layout? place) : FrameworkElement
{
    private const double High = 65, Corner = 8, Frame = 3, PartCorner = 4;

    /// The two screens of 다음 화면: a screen's height and corner, and the room between them.
    private const double SmallHigh = 45, SmallCorner = 7, SmallGap = 13;

    private const double GlyphSize = 20;

    /// How strongly the part is filled: over the screen at rest, and on the chosen tile.
    private const double RestFill = 0.42, ChosenFill = 0.88;

    private bool chosen;

    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size room) => new(double.IsInfinity(room.Width) ? 0 : room.Width, High);

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        if (all.Width <= 2 * Frame) return;
        if (place?.Kind == "next")
        {
            double w = (all.Width - SmallGap) / 2, y = (all.Height - SmallHigh) / 2;
            Screen(dc, new Rect(0, y, w, SmallHigh), SmallCorner);
            var next = new Rect(w + SmallGap, y, w, SmallHigh);
            Screen(dc, next, SmallCorner);
            Part(dc, Rect.Inflate(next, -Frame - 1, -Frame - 1));
            return;
        }
        Screen(dc, all, Corner);
        if (place?.Kind == "topmost") return; // the switch stands on this plane
        if (place is null || place.Kind == "restore")
        {
            var words = new FormattedText((place?.Glyph ?? G.Info).ToString(), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.IconFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                GlyphSize, Ink, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(words, new Point((all.Width - words.Width) / 2, (all.Height - words.Height) / 2));
            return;
        }
        var inside = Rect.Inflate(all, -Frame, -Frame);
        Part(dc, new Rect(inside.X + inside.Width * place.X, inside.Y + inside.Height * place.Y, inside.Width * place.W, inside.Height * place.H));
    }

    private Brush Ink => chosen ? Theme.P.TextDim : Theme.P.TextFaint;

    /// A screen: a tile's plane, a step from what it lies on; on the chosen tile the window's own ground, which stands out from it.
    private void Screen(DrawingContext dc, Rect box, double corner)
    {
        dc.DrawGeometry(chosen ? Theme.P.Solid : Theme.P.Tile, null, SmoothBorder.Shape(box, new CornerRadius(corner)));
        dc.DrawGeometry(null, new Pen(Theme.P.CardLine, 1), SmoothBorder.Shape(Rect.Inflate(box, -0.5, -0.5), new CornerRadius(corner), 0.5));
    }

    private void Part(DrawingContext dc, Rect box)
    {
        dc.PushOpacity(chosen ? ChosenFill : RestFill);
        dc.DrawGeometry(Ink, null, SmoothBorder.Shape(box, new CornerRadius(PartCorner)));
        dc.Pop();
    }
}
