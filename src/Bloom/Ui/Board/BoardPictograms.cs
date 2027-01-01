using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The small pictures of the 카드 drawer and of an empty board: what a press will make, drawn from the board's own tints
/// and the theme's grays. Each is drawn in units of its own box and kept as one frozen drawing.
internal static class BoardPictograms
{
    /// The box a drawer picture is drawn in, and how wide it shows.
    private const double CardW = 96, CardH = 60, CardShown = 70;

    /// The box of an empty board's picture.
    public const double WayW = 176, WayH = 108;

    private const double Corner = 6;

    private static readonly StickyColor[] Stripes = [StickyColor.Rose, StickyColor.Amber, StickyColor.Mint, StickyColor.Sky, StickyColor.Lavender];

    public static FrameworkElement ImageFile() => Card(dc => Photo(dc, Plate));

    public static FrameworkElement Markdown() => Card(dc =>
    {
        dc.DrawRoundedRectangle(null, Line(1), Half(Plate), Corner, Corner);
        Bar(dc, 10, 13, 42, 6, Theme.P.Text);
        Bar(dc, 10, 28, 74, 5, Theme.P.TextFaint);
        Bar(dc, 10, 42, 54, 5, Theme.P.TextFaint);
    });

    public static FrameworkElement ColorToken() => Card(dc =>
    {
        double w = CardW / Stripes.Length;
        dc.PushClip(Rounded(Plate));
        for (int i = 0; i < Stripes.Length; i++) dc.DrawRectangle(Ink(Stripes[i]), null, new Rect(i * w, 0, w + 0.5, CardH));
        dc.Pop();
    });

    public static FrameworkElement Typo() => Card(dc =>
    {
        dc.DrawRoundedRectangle(Paper, null, Plate, Corner, Corner);
        Words(dc, "가Ag", 34, PaperInk, new Point(CardW / 2, CardH / 2));
    });

    public static FrameworkElement Compare() => Card(dc =>
    {
        Photo(dc, Plate);
        dc.PushClip(Rounded(Plate));
        dc.DrawRectangle(Veil, null, new Rect(CardW / 2, 0, CardW / 2, CardH));
        dc.Pop();
        dc.DrawRectangle(Palette.OffWhiteBrush, null, new Rect((CardW / 2) - 1, 0, 2, CardH));
        dc.DrawEllipse(Palette.OffWhiteBrush, null, new Point(CardW / 2, CardH / 2), 7, 7);
    });

    public static FrameworkElement Frame() => Card(dc =>
    {
        dc.DrawRoundedRectangle(null, Line(2), new Rect(1, 1, CardW - 2, CardH - 2), Corner, Corner);
        StickyColor[] cards = [StickyColor.Sky, StickyColor.Mint, StickyColor.Rose];
        for (int i = 0; i < cards.Length; i++) dc.DrawRoundedRectangle(Ink(cards[i]), null, new Rect(10 + (i * 27), 11, 22, 38), 3, 3);
    });

    public static FrameworkElement LabResult() => Card(dc =>
    {
        dc.DrawRoundedRectangle(Ink(StickyColor.Lavender), null, Plate, Corner, Corner);
        Words(dc, "Ag", 30, PaperInk, new Point(36, CardH / 2));
        dc.DrawRoundedRectangle(PaperInk, null, new Rect(62, 11, 9, 38), 2, 2);
        dc.DrawRoundedRectangle(Veil, null, new Rect(76, 11, 9, 38), 2, 2);
    });

    /// 붙여넣기: a clipboard with a picture in front of it.
    public static FrameworkElement Clipboard() => Way(dc =>
    {
        dc.DrawRoundedRectangle(Theme.P.TileOn, null, new Rect(28, 12, 66, 84), 7, 7);
        dc.DrawRoundedRectangle(Theme.P.TextFaint, null, new Rect(46, 6, 30, 13), 5, 5);
        Bar(dc, 38, 34, 44, 4, Theme.P.TextDim);
        Bar(dc, 38, 46, 34, 4, Theme.P.TextDim);
        var picture = new Rect(68, 36, 72, 56);
        dc.DrawRoundedRectangle(Theme.P.TileOn, Line(2), Grown(picture, 4), 8, 8);
        Photo(dc, picture);
    });

    /// 파일 끌어다 놓기: two leaning sheets, one with a picture on it, and the pointer that carries them.
    public static FrameworkElement Files() => Way(dc =>
    {
        dc.PushTransform(new RotateTransform(-7, 66, 56));
        Sheet(dc, 38, 14);
        Bar(dc, 50, 46, 34, 4, Theme.P.TextDim);
        Bar(dc, 50, 57, 34, 4, Theme.P.TextDim);
        Bar(dc, 50, 68, 22, 4, Theme.P.TextDim);
        dc.Pop();
        dc.PushTransform(new RotateTransform(6, 112, 60));
        Sheet(dc, 86, 18);
        Photo(dc, new Rect(94, 46, 40, 44));
        dc.Pop();
        Pointer(dc, 128, 72);
    });

    /// 포스트잇: a note with its corner folded.
    public static FrameworkElement Note() => Way(dc =>
    {
        const double X = 48, Y = 14, Side = 82, Fold = 18;
        var ink = BoardInks.Tint(StickyColor.Amber);
        dc.DrawGeometry(Solid(ink), null, Shape(true, new(X, Y), new(X + Side, Y), new(X + Side, Y + Side - Fold), new(X + Side - Fold, Y + Side), new(X, Y + Side)));
        dc.DrawGeometry(Solid(Deeper(ink)), null, Shape(true, new(X + Side, Y + Side - Fold), new(X + Side - Fold, Y + Side), new(X + Side - Fold, Y + Side - Fold)));
        var words = Solid(Deeper(Deeper(ink)));
        Bar(dc, X + 11, Y + 18, 52, 4, words);
        Bar(dc, X + 11, Y + 31, 60, 4, words);
        Bar(dc, X + 11, Y + 44, 34, 4, words);
    });

    /// AI에게 맡기기: a list in the making, with the AI's spark at its corner.
    public static FrameworkElement Asked() => Way(dc =>
    {
        var box = new Rect(38, 18, 98, 78);
        dc.DrawRoundedRectangle(null, Pen(Theme.P.TextFaint, 1.5, new DashStyle([3, 2.5], 0)), box, 9, 9);
        for (int i = 0; i < 3; i++)
        {
            double y = 31 + (i * 18);
            bool made = i < 2;
            dc.DrawRoundedRectangle(made ? Theme.P.TextDim : null, made ? null : Pen(Theme.P.TextDim, 1.5), new Rect(50, y, 13, 13), 4, 4);
            Bar(dc, 71, y + 4.5, i == 1 ? 38 : i == 0 ? 48 : 28, 4, made ? Theme.P.Text : Theme.P.TextFaint);
        }
        dc.PushTransform(new TranslateTransform(24, 6));
        dc.DrawGeometry(Theme.P.Text, null, Theme.SparkleGeometry());
        dc.Pop();
    });

    // ── the pieces ──────────────────────────────────────────────────────────────────────────────

    private static readonly Rect Plate = new(0, 0, CardW, CardH);

    /// The fixed paper and ink of a specimen, the same in both themes as a specimen on the board is.
    private static readonly Brush Paper = Solid(Accents.LightGround), PaperInk = Solid(Accents.DarkGround);

    /// What dims the half of a comparison that lies behind.
    private static readonly Brush Veil = Solid(Color.FromArgb(0x80, Accents.DarkGround.R, Accents.DarkGround.G, Accents.DarkGround.B));

    private static Image Card(Action<DrawingContext> draw) => Picture(CardW, CardH, CardShown, draw);

    private static Image Way(Action<DrawingContext> draw) => Picture(WayW, WayH, WayW, draw);

    private static Image Picture(double w, double h, double shown, Action<DrawingContext> draw)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // the whole box, so every picture has one scale
            draw(dc);
            dc.Pop();
        }
        return new Image { Source = new DrawingImage(group), Width = shown, Height = shown * h / w, Stretch = Stretch.Uniform };
    }

    /// A small photograph: two round things on a cool ground.
    private static void Photo(DrawingContext dc, Rect at)
    {
        dc.PushClip(Rounded(at));
        dc.DrawRectangle(Solid(Deeper(BoardInks.Tint(StickyColor.Sky))), null, at);
        dc.DrawEllipse(Ink(StickyColor.Amber), null, new Point(at.Right - (at.Width * 0.08), at.Top + (at.Height * 0.12)), at.Height * 0.3, at.Height * 0.3);
        var middle = new Point(at.X + (at.Width * 0.42), at.Y + (at.Height * 0.58));
        double r = at.Height * 0.42;
        dc.DrawEllipse(Ink(StickyColor.Rose), null, middle, r, r);
        var rib = Pen(Solid(Deeper(BoardInks.Tint(StickyColor.Rose))), Math.Max(0.8, r / 22));
        for (int i = 0; i < 8; i++)
        {
            double a = Math.PI * i / 4;
            dc.DrawLine(rib, middle, new Point(middle.X + (Math.Cos(a) * r), middle.Y + (Math.Sin(a) * r)));
        }
        dc.Pop();
    }

    private static void Sheet(DrawingContext dc, double x, double y)
    {
        const double W = 56, H = 76, Fold = 15;
        dc.DrawGeometry(Theme.P.TileOn, Pen(Theme.P.TextFaint, 1.5), Shape(true, new(x, y), new(x + W - Fold, y), new(x + W, y + Fold), new(x + W, y + H), new(x, y + H)));
        dc.DrawGeometry(null, Pen(Theme.P.TextFaint, 1.5), Shape(false, new(x + W - Fold, y), new(x + W - Fold, y + Fold), new(x + W, y + Fold)));
    }

    private static void Pointer(DrawingContext dc, double x, double y) =>
        dc.DrawGeometry(Theme.P.Text, Pen(Theme.P.Solid, 1.5), Shape(true, new(x, y), new(x, y + 20), new(x + 5, y + 15.5), new(x + 8.5, y + 23), new(x + 12, y + 21.5), new(x + 8.5, y + 14), new(x + 15, y + 14)));

    private static StreamGeometry Shape(bool closed, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var c = geometry.Open())
        {
            c.BeginFigure(points[0], true, closed);
            c.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    private static void Bar(DrawingContext dc, double x, double y, double w, double h, Brush ink) => dc.DrawRoundedRectangle(ink, null, new Rect(x, y, w, h), h / 2, h / 2);

    private static void Words(DrawingContext dc, string text, double size, Brush ink, Point middle)
    {
        var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, Theme.Semi, FontStretches.Normal), size, ink, 1);
        dc.DrawText(words, new Point(middle.X - (words.Width / 2), middle.Y - (words.Height / 2)));
    }

    private static RectangleGeometry Rounded(Rect at) => new(at, Corner, Corner);

    private static Rect Grown(Rect at, double by) => new(at.X - by, at.Y - by, at.Width + (by * 2), at.Height + (by * 2));

    private static Rect Half(Rect at) => new(at.X + 0.5, at.Y + 0.5, at.Width - 1, at.Height - 1);

    private static Pen Line(double width) => Pen(Theme.P.TextFaint, width);

    private static Pen Pen(Brush ink, double width, DashStyle? dash = null) => new(ink, width) { DashStyle = dash ?? DashStyles.Solid, LineJoin = PenLineJoin.Round };

    private static SolidColorBrush Ink(StickyColor slot) => Solid(BoardInks.Tint(slot));

    private static SolidColorBrush Solid(Color c) => BoardPanelKit.Frozen(c);

    /// A darker shade of `c`, for a fold, a rib or words on it.
    private static Color Deeper(Color c)
    {
        const double Keep = 0.72;
        return Color.FromRgb((byte)(c.R * Keep), (byte)(c.G * Keep), (byte)(c.B * Keep));
    }
}
