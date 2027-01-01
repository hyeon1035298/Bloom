using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The launcher in `style`, made small for the choice of one (StyleTiles): a desk, the window on it and a few of the home's
/// plates, their words as bars. It has that style's own colours, corners and glass (Palette.Of, StyleForm.Of) whichever
/// one is in use, in the theme and the accent shown.
internal sealed class StylePicture : FrameworkElement
{
    /// What the picture is laid out in: the launcher at its default size, as it is on the screen.
    public const double Wide = 1240, Tall = 796;

    /// How much of the picture the window takes, the desk being seen round it.
    private const double WindowShare = 0.9;

    /// The home's plates from the window's edges, from its bands and from each other.
    private const double Edge = 16, Band = 8, Gap = 12;

    private readonly string style;
    private readonly ArtKit.Words words;
    private DrawingContext dc = null!;
    private Palette p = null!;
    private StyleForm form = null!;

    public StylePicture(string style)
    {
        this.style = style;
        words = new(this);
        IsHitTestVisible = false;
    }

    /// As wide as there is room for, in the launcher's proportions.
    protected override Size MeasureOverride(Size room)
    {
        double wide = Math.Min(room.Width, Wide);
        return new(wide, Math.Round(wide * Tall / Wide));
    }

    /// What a drawing was made for.
    private readonly record struct Look(bool Dark, AccentPreset? Accent, Size Size, double Dpi, CornerRadius Clip, GlassLook Glass);

    /// Each style's drawing as made last: the page is built anew with every change on it, and has its pictures at once.
    private static readonly Dictionary<string, (Look look, DrawingGroup drawing)> Made = new();

    protected override void OnRender(DrawingContext drawing)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        // The outer corners and the contrast of the inks depend on the window around the sample, too.
        var look = new Look(Theme.P.Dark, Accents.Current, RenderSize, VisualTreeHelper.GetDpi(this).PixelsPerDip, Radii.Raised, GlassLook.Window(Theme.P.Dark));
        if (!Made.TryGetValue(style, out var last) || last.look != look)
        {
            var made = new DrawingGroup();
            words.Forget();
            using (dc = made.Open()) Draw(look);
            made.Freeze();
            Made[style] = last = (look, made);
        }
        drawing.DrawDrawing(last.drawing);
    }

    private void Draw(Look look)
    {
        (p, form) = (Palette.Of(style, look.Dark, look.Accent), StyleForm.Of(style));
        dc.PushClip(SmoothBorder.Shape(new Rect(RenderSize), look.Clip));
        Desk();
        double fit = ActualWidth / Wide * WindowShare;
        dc.PushTransform(new MatrixTransform(fit, 0, 0, fit, (ActualWidth - Wide * fit) / 2, (ActualHeight - Tall * fit) / 2));
        Window(look.Dark ? form.Dark : form.Light, 1 / fit);
        Home();
        dc.Pop();
        dc.Pop();
    }

    /// The desk with two soft lights on it, which the glass is seen by.
    private void Desk()
    {
        if (style == UiStyle.LiquidKey)
        {
            dc.DrawRectangle(p.Solid, null, new Rect(RenderSize));
            Light(p.Text.Color, .18, .48);
            return;
        }
        dc.DrawRectangle(p.ScreenDesk, null, new Rect(RenderSize));
        Light(p.Accent.Color, 0.12, 0.3);
        Light(p.Gemini.Color, 0.9, 0.75);
    }

    private void Light(Color colour, double x, double y)
    {
        const byte strength = 0xA0;
        var soft = new RadialGradientBrush(colour with { A = strength }, colour with { A = 0 });
        soft.Freeze();
        double reach = ActualWidth * 0.55;
        dc.DrawEllipse(soft, null, new Point(ActualWidth * x, ActualHeight * y), reach, reach);
    }

    /// The window: its shadow, its glass with the light on its rim, the search line and the foot. `pixel`: one of the screen's.
    private void Window(GlassLook look, double pixel)
    {
        var whole = new Rect(0, 0, Wide, Tall);
        var shape = SmoothBorder.Shape(whole, new CornerRadius(form.Corners.Window));
        for (int i = 1; i <= 4; i++)
        {
            var wider = whole;
            wider.Inflate(i * 7, i * 7);
            wider.Offset(0, 8);
            // round the window alone: its glass is seen through
            var round = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(wider, form.Corners.Window, form.Corners.Window), shape);
            dc.DrawGeometry(Ink(p.MenuOuter, 0.35), null, round);
        }
        dc.DrawGeometry(ArtKit.B(ArtKit.Argb(look.Tint)), null, shape);
        var rim = new LinearGradientBrush { StartPoint = look.RimFrom, EndPoint = look.RimTo };
        foreach (var (at, colour) in look.Rim) rim.GradientStops.Add(new GradientStop(colour, at));
        rim.Freeze();
        whole.Inflate(-pixel / 2, -pixel / 2);
        dc.DrawGeometry(null, new Pen(rim, pixel), SmoothBorder.Shape(whole, new CornerRadius(form.Corners.Window)));

        if (form.Bands.Lines)
            foreach (double y in new[] { LauncherSpace.Bar, Tall - LauncherSpace.Foot })
                dc.DrawRectangle(Ink(p.Line), null, new Rect(0, y, Wide, pixel));
        double search = LauncherSpace.Bar / 2, foot = Tall - LauncherSpace.Foot / 2;
        Glyph(G.Search, 20, p.TextOnFrame, 34, search);
        Bar(58, search, 190, 13, p.TextOnFrame);
        Glyph(G.Settings, 20, p.TextOnFrame, Wide - 34, search);
        dc.DrawEllipse(Ink(p.Text), null, new Point(33, foot), 8, 8);
        Bar(52, foot, 42, 10, p.TextOnFrame);
        var edit = new Rect(Wide - 24 - 86, foot - 14, 86, 28);
        Plane(edit, Radius(form.Corners.Press * edit.Height), p.Btn);
        Bar(edit.X + 16, foot, 54, 10, p.Text);
    }

    /// The home: two plates side by side, a narrower column of them, and one across.
    private void Home()
    {
        const double top = LauncherSpace.Bar + Band, bottom = Tall - LauncherSpace.Foot - Band;
        const double left = 796, high = 388, usage = 236;
        double column = Edge + left + Gap, side = Wide - Edge - column;
        Tokens(new Rect(Edge, top, left, high));
        Usage(new Rect(column, top, side, usage));
        Switches(new Rect(column, top + usage + Gap, side, high - usage - Gap));
        Apps(new Rect(Edge, top + high + Gap, Wide - 2 * Edge, bottom - top - high - Gap));
    }

    /// A plate, its corners the larger ones where they lie in the window's.
    private void Plate(Rect r, bool topLeft = false, bool topRight = false, bool foot = false)
    {
        double Of(bool outer) => outer ? form.Corners.Outer : form.Corners.Card;
        Plane(r, new CornerRadius(Of(topLeft), Of(topRight), Of(foot), Of(foot)), p.Card);
    }

    private static readonly double[] Days = [0.42, 0.40, 0.68, 0.82, 0.71, 0.66, 0.76, 0.40, 0.36, 0.74, 0.84, 0.80, 0.72, 0.88, 0.44, 0.38, 0.72, 0.79, 0.76, 0.81, 0.80, 0.36, 0.40, 0.95, 0.70, 0.62];

    /// What was used by day, today in the accent, and by what.
    private void Tokens(Rect r)
    {
        Plate(r, topLeft: true);
        Bar(r.X + 20, r.Y + 28, 58, 12, p.Text);
        Say("28.4M", 40, form.Words.Figure, p.Text, r.X + 20, r.Y + 72);
        const double tallest = 220, step = 14, wide = 10;
        List<Rect> weekdays = [], weekends = [], current = [];
        for (int i = 0; i < Days.Length; i++)
        {
            double tall = tallest * Days[i];
            bool today = i == Days.Length - 1, off = i % 7 is 0 or 1;
            var bar = new Rect(r.X + 20 + i * step, r.Bottom - 24 - tall, wide, tall);
            (today ? current : off ? weekends : weekdays).Add(bar);
        }
        StrokeRow.Draw(dc, Ink(p.BarDay), weekdays, 3);
        StrokeRow.Draw(dc, Ink(p.Bar), weekends, 3);
        StrokeRow.Draw(dc, Ink(p.Accent), current, 3);
        var makers = new[] { p.Claude, p.Claude, p.ChatGpt, p.Gemini };
        for (int i = 0; i < makers.Length; i++)
        {
            double x = r.X + 424, y = r.Y + 64 + i * 86;
            Plane(new Rect(x, y - 20, 40, 40), Radius(form.Corners.App * 40), p.Tile);
            dc.DrawEllipse(Ink(makers[i]), null, new Point(x + 20, y), 8, 8);
            Bar(x + 56, y - 9, 104 - i * 12, 11, p.Text);
            Bar(x + 56, y + 11, 74, 10, p.TextFaint);
            Bar(r.Right - 20 - 60, y, 60, 11, p.TextDim);
        }
    }

    /// What is left of each account.
    private void Usage(Rect r)
    {
        Plate(r, topRight: true);
        Bar(r.X + 20, r.Y + 28, 78, 12, p.Text);
        var accounts = new[] { (p.Claude, 53), (p.ChatGpt, 79), (p.Gemini, 38) };
        const int marks = 20;
        List<Rect> left = [], used = [];
        for (int i = 0; i < accounts.Length; i++)
        {
            var (maker, share) = accounts[i];
            double y = r.Y + 82 + i * 58;
            dc.DrawEllipse(Ink(maker), null, new Point(r.X + 28, y), 8, 8);
            Bar(r.X + 48, y, 60, 11, p.Text);
            for (int m = 0; m < marks; m++)
                (m * 100 < share * marks ? left : used).Add(new Rect(r.X + 126 + m * 10, y - 8, 4, 16));
            Say(share.ToString(System.Globalization.CultureInfo.InvariantCulture), 24, form.Words.Figure, p.Text, r.Right - 20 - 28, y);
        }
        StrokeRow.Draw(dc, Ink(p.Text), left, 0);
        StrokeRow.Draw(dc, Ink(p.Track), used, 0);
    }

    /// Four of the PC's switches, one of them on.
    private void Switches(Rect r)
    {
        Plate(r);
        char[] what = [G.Volume, G.Bell, G.Screen, G.Camera];
        const double seat = 40;
        for (int i = 0; i < what.Length; i++)
        {
            double x = r.X + 20 + i % 2 * 184, y = r.Y + r.Height / 2 + (i / 2 * 2 - 1) * 29;
            Plane(new Rect(x, y - seat / 2, seat, seat), Radius(form.Corners.Seat * seat), i == 0 ? p.On : p.Tile);
            Glyph(what[i], 20, i == 0 ? p.OnFg : p.TileFg, x + seat / 2, y);
            Bar(x + seat + 14, y, 80 - i % 3 * 12, 11, p.Text);
        }
    }

    /// The tools, the first of them chosen.
    private void Apps(Rect r)
    {
        Plate(r, foot: true);
        char[] what = [G.Globe, G.Search, G.Paste, G.Stopwatch, G.Calendar, G.Camera, G.Folder, G.Pen, G.Palette, G.Board, G.Chat, G.Bookmark];
        const int columns = 6;
        const double pad = 10, seat = 48;
        double wide = (r.Width - 2 * pad) / columns, tall = (r.Height - 2 * pad) / Math.Ceiling(what.Length / (double)columns);
        for (int i = 0; i < what.Length; i++)
        {
            var cell = new Rect(r.X + pad + i % columns * wide, r.Y + pad + i / columns * tall, wide, tall);
            double middle = cell.X + wide / 2, y = cell.Y + tall / 2 - 14;
            if (i == 0) Plane(cell, Radius(form.Corners.Row), p.Selected);
            Plane(new Rect(middle - seat / 2, y - seat / 2, seat, seat), Radius(form.Corners.App * seat), i == 0 ? p.TileOn : p.Tile);
            Glyph(what[i], 24, p.TileFg, middle, y);
            double name = 64 - i % 4 * 8;
            Bar(middle - name / 2, y + 44, name, 10, p.TextDim);
        }
    }

    // ── what it is drawn with ──
    private static CornerRadius Radius(double all) => new(all);

    /// A colour of the style as it is now, `share` of it: the palette it came from is this drawing's alone.
    private static SolidColorBrush Ink(SolidColorBrush colour, double share = 1) => ArtKit.B(ArtKit.Fade(ArtKit.Argb(colour.Color), share));

    private void Plane(Rect r, CornerRadius corners, SolidColorBrush fill) => dc.DrawGeometry(Ink(fill), null, SmoothBorder.Shape(r, corners));

    /// Words as a bar, the middle of their line at `y`: a little fainter than they would be, being filled.
    private void Bar(double x, double y, double width, double height, SolidColorBrush colour) =>
        dc.DrawRoundedRectangle(Ink(colour, 0.6), null, new Rect(x, y - height / 2, width, height), height / 2, height / 2);

    private void Glyph(char glyph, double size, SolidColorBrush colour, double x, double y)
    {
        var t = words.Glyph(glyph, size, ArtKit.Argb(colour.Color));
        dc.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2));
    }

    private void Say(string figure, double size, FontWeight weight, SolidColorBrush colour, double x, double y)
    {
        var t = words.Text(figure, size, weight, ArtKit.Argb(colour.Color));
        dc.DrawText(t, new Point(x, y - t.Height / 2));
    }
}
