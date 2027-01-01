using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// Draws marks over an artboard: places are given in the board's own units and lines, words and pills keep their size on
/// the screen whatever the zoom.
internal readonly struct StudioPen(DrawingContext dc, StudioBoard board, Func<Rect, Rect> screen, double dpi)
{
    private const double PillHeight = 20, PillPad = 6, PillCorner = 5, WordSize = 12;

    public DrawingContext Dc => dc;

    /// A place in the board's own units on the screen.
    public Rect At(Rect own) => screen(board.OnCanvas(own));

    public Point At(double x, double y) => At(new Rect(x, y, 0, 0)).TopLeft;

    /// The whole board on the screen.
    public Rect Whole => screen(board.Place);

    /// What `pixels` on the screen are in the board's own units.
    public double Own(double pixels) => pixels / Math.Max(1e-6, At(new Rect(0, 0, 1, 1)).Width);

    /// A hairline box round a place.
    public void Box(Rect own, Brush ink, double thickness = 1, bool dashed = false) => dc.DrawRectangle(null, Line(ink, thickness, dashed), Snap(At(own)));

    /// A line across the board at `y` (dashed: a line the letters stand on), rising by `slope` of its width.
    public void Level(double y, double slope, double width, Brush ink) => dc.DrawLine(Line(ink, 1, true), At(0, y), At(width, y + slope * width));

    /// A bracket from `x0` to `x1` at `y`, for the room between two things.
    public void Gap(double x0, double x1, double y, Brush ink)
    {
        const double Tick = 4;
        var pen = Line(ink, 1.5, false);
        Point a = At(x0, y), b = At(x1, y);
        dc.DrawLine(pen, a, b);
        dc.DrawLine(pen, new Point(a.X, a.Y - Tick), new Point(a.X, a.Y + Tick));
        dc.DrawLine(pen, new Point(b.X, b.Y - Tick), new Point(b.X, b.Y + Tick));
    }

    /// An arrow from one point on the screen to another.
    public void Arrow(Point from, Point to, Brush ink)
    {
        const double Head = 6;
        var pen = Line(ink, 1.75, false);
        var along = to - from;
        if (along.Length < 1) return;
        along.Normalize();
        var side = new Vector(-along.Y, along.X);
        dc.DrawLine(pen, from, to);
        dc.DrawLine(pen, to, to - along * Head + side * Head * 0.6);
        dc.DrawLine(pen, to, to - along * Head - side * Head * 0.6);
    }

    /// Words on a small filled plate, its middle at `centre` (on the screen).
    public void Pill(string text, Point centre, Brush fill, Brush ink)
    {
        var words = Words(text, WordSize, ink, FontWeights.SemiBold, dpi);
        var plate = new Rect(centre.X - words.Width / 2 - PillPad, centre.Y - PillHeight / 2, words.Width + 2 * PillPad, PillHeight);
        dc.DrawRoundedRectangle(fill, null, plate, PillCorner, PillCorner);
        dc.DrawText(words, new Point(plate.X + PillPad, plate.Y + (PillHeight - words.Height) / 2));
    }

    public static Pen Line(Brush ink, double thickness, bool dashed)
    {
        var pen = new Pen(StudioInk.Still(ink), thickness);
        if (dashed) pen.DashStyle = new DashStyle([4, 3], 0);
        return pen;
    }

    /// Squares in two tones of the theme, where a picture lets what is behind it through. They keep their size whatever
    /// the zoom and start at the picture's corner.
    public static void Checks(DrawingContext dc, Rect place)
    {
        const double Square = 9;
        var tiles = new GeometryGroup();
        tiles.Children.Add(new RectangleGeometry(new Rect(0, 0, Square, Square)));
        tiles.Children.Add(new RectangleGeometry(new Rect(Square, Square, Square, Square)));
        var both = new Rect(0, 0, 2 * Square, 2 * Square);
        var brush = new DrawingBrush(new GeometryDrawing(StudioInk.Still(Theme.P.Tile), null, tiles))
        {
            TileMode = TileMode.Tile,
            Viewport = Rect.Offset(both, place.X, place.Y),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = both,
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        dc.DrawRectangle(StudioInk.Still(Theme.P.Solid), null, place);
        dc.DrawRectangle(brush, null, place);
    }

    /// A box moved onto whole pixels, so a hairline stays one.
    public static Rect Snap(Rect r) => r.IsEmpty ? r : new Rect(Math.Round(r.X) + 0.5, Math.Round(r.Y) + 0.5, Math.Max(0, Math.Round(r.Width)), Math.Max(0, Math.Round(r.Height)));

    public static FormattedText Words(string text, double size, Brush ink, FontWeight weight, double dpi) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, weight, FontStretches.Normal), size, StudioInk.Still(ink), dpi);
}
