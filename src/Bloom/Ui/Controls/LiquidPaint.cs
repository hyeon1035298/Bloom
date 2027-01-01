using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How a slider is drawn in the lit style (SliderLine, LiquidThumb): one line running under a small neutral handle, or under
/// clear glass that shows it bent (LiquidLens). The light comes from the upper left, whichever way the line runs.
internal static class LiquidPaint
{
    /// The handle at rest is lower than the style's own, and as long.
    public const double RestAcross = 10.0 / 14;

    /// How far the shade goes past the handle and past the glass, how much lower it lies, and in how many rings.
    private const double RestReach = 2.5, GlassReach = 4.5, ShadeDown = 1.75;
    private const int Rings = 4;

    /// The room at either end in which the line's climb inside the rim fades out.
    private const double ClimbRoom = 6;

    private static readonly Brush DarkShade = Ink(0x14000000), LightShade = Ink(0x080A1840);

    // white where light gathers at the two edges, a breath of shade under the upper one
    private static readonly Brush DarkBody = Fall(new(0, 0), new(0, 1), (0x30FFFFFF, 0), (0x0EFFFFFF, .2), (0x08FFFFFF, .5), (0x10FFFFFF, .8), (0x2CFFFFFF, 1));
    private static readonly Brush LightBody = Fall(new(0, 0), new(0, 1), (0x50FFFFFF, 0), (0x0C0A2748, .22), (0x040A2748, .5), (0x24FFFFFF, .8), (0x6CFFFFFF, 1));

    // the edge itself, and the light just inside it: on a pale ground a white edge alone would be lost
    private static readonly Pen DarkRim = Line(0xD8FFFFFF, 0x40FFFFFF, 0xA0FFFFFF), LightRim = Line(0x260A2748, 0x3A0A2748, 0x5C0A2748);
    private static readonly Pen DarkInner = Line(0x26FFFFFF, 0x08FFFFFF, 0x3CFFFFFF), LightInner = Line(0xF0FFFFFF, 0x24FFFFFF, 0xE0FFFFFF);

    /// The line and its handle at rest. `handle`: the ink of one whose line has no colour of its own.
    public static void Rest(DrawingContext dc, Rect room, bool upright, double share, SliderSize size, Brush fill, Brush rest, Brush handle, Palette p)
    {
        double length = upright ? room.Height : room.Width, at = SliderLine.At(share, length, size);
        Under(dc, room, upright, length, Tip(at, length, size), size, fill, rest);
        Handle(dc, room, upright, at, size, Body(fill, rest, handle, p), p);
    }

    /// The line filled between two handles.
    public static void Between(DrawingContext dc, Rect room, double from, double to, SliderSize size, Brush fill, Brush rest, Palette p)
    {
        double low = SliderLine.At(from, room.Width, size), high = SliderLine.At(to, room.Width, size);
        SliderLine.Piece(dc, room, false, 0, room.Width, size, rest);
        SliderLine.Piece(dc, room, false, low, high, size, fill);
        Handle(dc, room, false, low, size, p.Knob, p);
        Handle(dc, room, false, high, size, p.Knob, p);
    }

    /// The line under glass. `clear`: how much of the handle has turned to glass, 0 to 1.
    public static void Glass(DrawingContext dc, Rect room, bool upright, LiquidLens lens, double share, SliderSize size, Brush fill, Brush rest, Brush handle, double clear, Palette p)
    {
        double length = upright ? room.Height : room.Width, tip = Tip(SliderLine.At(share, length, size), length, size);
        var box = Box(room, upright, lens.From, lens.To, lens.Half);
        double round = lens.Half;

        // beside the glass the line as it is, with the shade on it; both would show through the glass unbent
        var around = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd,
            Children = { new RectangleGeometry(Rect.Inflate(Rect.Union(room, box), 2 * GlassReach, 2 * GlassReach)), new RectangleGeometry(box, round, round) },
        };
        around.Freeze();
        dc.PushClip(around);
        Under(dc, room, upright, length, tip, size, fill, rest);
        Shade(dc, box, round, RestReach + (GlassReach - RestReach) * clear, p);
        dc.Pop();

        dc.DrawRoundedRectangle(p.Dark ? DarkBody : LightBody, null, box, round, round);
        Through(dc, room, upright, lens, tip, fill, rest);
        Edge(dc, box, round, 1.5, p.Dark ? DarkInner : LightInner);
        Edge(dc, box, round, 0.5, p.Dark ? DarkRim : LightRim);
        if (clear >= 1) return;
        dc.PushOpacity(1 - clear);
        dc.DrawRoundedRectangle(Body(fill, rest, handle, p), null, box, round, round);
        dc.Pop();
    }

    /// How much of the line's climb is left at an end of the glass with `room` of the line beyond it.
    public static double Climbs(double room) => Math.Clamp(room / ClimbRoom, 0, 1);

    /// Where the filled part ends under a handle whose middle is `at`: there, but for the last stretch at either end, where it
    /// runs out to the line's own. So through clear glass the least value shows no colour and the most nothing else.
    public static double Tip(double at, double length, SliderSize size)
    {
        double half = size.Along / 2;
        double Missing(double room) => half * (1 - Math.Clamp(room / half, 0, 1));
        return at - Missing(at - half) + Missing(length - half - at);
    }

    // without its colour the line is one piece: two would show where they overlap, as its ink is not solid
    private static void Under(DrawingContext dc, Rect room, bool upright, double length, double tip, SliderSize size, Brush fill, Brush rest)
    {
        if (fill == rest) SliderLine.Piece(dc, room, upright, 0, length, size, rest);
        else
        {
            SliderLine.Piece(dc, room, upright, Math.Max(0, tip - size.Bar), length, size, rest); // behind the fill's round end
            SliderLine.Piece(dc, room, upright, 0, tip, size, fill);
        }
    }

    private static Brush Body(Brush fill, Brush rest, Brush handle, Palette p) => fill == rest ? handle : p.Knob;

    private static void Handle(DrawingContext dc, Rect room, bool upright, double at, SliderSize size, Brush ink, Palette p)
    {
        double half = size.Across * RestAcross / 2;
        var box = Box(room, upright, at - size.Along / 2, at + size.Along / 2, half);
        Shade(dc, box, half, RestReach, p);
        dc.DrawRoundedRectangle(ink, null, box, half, half);
        Edge(dc, box, half, 0.5, new Pen(p.Edge, 1)); // on a pale ground the shade alone does not tell it from the line
    }

    private static void Shade(DrawingContext dc, Rect box, double round, double reach, Palette p)
    {
        box.Offset(0, ShadeDown);
        for (int i = Rings; i > 0; i--)
        {
            double past = reach * i / Rings;
            dc.DrawRoundedRectangle(p.Dark ? DarkShade : LightShade, null, Rect.Inflate(box, past, past), round + past, round + past);
        }
    }

    private static void Edge(DrawingContext dc, Rect box, double round, double inside, Pen pen)
    {
        if (Math.Min(box.Width, box.Height) <= 2 * inside) return;
        dc.DrawRoundedRectangle(null, pen, Rect.Inflate(box, -inside, -inside), round - inside, round - inside);
    }

    /// The line as the glass shows it: all of it in the ink of the rest, and over that what is filled.
    private static void Through(DrawingContext dc, Rect room, bool upright, LiquidLens lens, double tip, Brush fill, Brush rest)
    {
        var side = lens.Side();
        double end = lens.Seen(tip), round = Math.Min(lens.Thick, lens.To - end); // square again as it meets the far rim
        int filled = fill == rest ? 0 : LiquidLens.Count(side, end - round);
        if (filled < side.Length) dc.DrawGeometry(rest, null, Shape(room, upright, lens, side, side.Length, end, round));
        if (filled > 0) dc.DrawGeometry(fill, null, Shape(room, upright, lens, side, filled, end, round));
    }

    /// The first `count` points of `side` and their mirror image. All of them close along the far rim, fewer with a round end.
    private static StreamGeometry Shape(Rect room, bool upright, LiquidLens lens, Point[] side, int count, double end, double round)
    {
        Point To(double along, double across) => Place(room, upright, along, across);
        var rim = new Size(lens.Half, lens.Half);
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            draw.BeginFigure(To(side[0].X, -side[0].Y), true, true);
            for (int i = 1; i < count; i++) draw.LineTo(To(side[i].X, -side[i].Y), false, true);
            if (count == side.Length) draw.ArcTo(To(side[^1].X, side[^1].Y), rim, 0, false, SweepDirection.Clockwise, false, true);
            else
            {
                Point last = side[count - 1], next = side[count];
                double start = end - round, y = last.Y + (next.Y - last.Y) * Math.Clamp((start - last.X) / (next.X - last.X), 0, 1);
                var curve = upright ? new Size(y, round) : new Size(round, y);
                draw.LineTo(To(start, -y), false, true);
                draw.ArcTo(To(end, 0), curve, 0, false, SweepDirection.Clockwise, false, true);
                draw.ArcTo(To(start, y), curve, 0, false, SweepDirection.Clockwise, false, true);
            }
            for (int i = count - 1; i >= 0; i--) draw.LineTo(To(side[i].X, side[i].Y), false, true);
            draw.ArcTo(To(side[0].X, -side[0].Y), rim, 0, false, SweepDirection.Clockwise, false, true);
        }
        shape.Freeze();
        return shape;
    }

    /// A point `along` the line from the end it fills from and `across` off its middle. Upright it is a quarter turn, no
    /// mirror image, so an arc bends the same way in both.
    private static Point Place(Rect room, bool upright, double along, double across) => upright
        ? new(room.X + room.Width / 2 + across, room.Bottom - along)
        : new(room.X + along, room.Y + room.Height / 2 + across);

    private static Rect Box(Rect room, bool upright, double from, double to, double half) => new(Place(room, upright, from, -half), Place(room, upright, to, half));

    private static Color Colour(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static SolidColorBrush Ink(uint argb)
    {
        var ink = new SolidColorBrush(Colour(argb));
        ink.Freeze();
        return ink;
    }

    private static LinearGradientBrush Fall(Point from, Point to, params (uint Argb, double At)[] stops)
    {
        var fall = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (argb, at) in stops) fall.GradientStops.Add(new GradientStop(Colour(argb), at));
        fall.Freeze();
        return fall;
    }

    private static Pen Line(uint top, uint side, uint foot)
    {
        var line = new Pen(Fall(new(.23, 0), new(.77, 1), (top, 0), (side, .34), (side, .66), (foot, 1)), 1);
        line.Freeze();
        return line;
    }
}
