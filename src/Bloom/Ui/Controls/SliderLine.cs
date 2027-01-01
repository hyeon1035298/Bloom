using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How every slider is drawn: a thin line filled as far as its handle, or between its two, the handle with a little room on
/// either side of it. A level one fills from the left, an upright one from the foot. The lit style draws both its own way
/// (LiquidPaint), at the same places.
internal static class SliderLine
{
    /// The shade under a handle that floats: how far each of its rings goes past it, how much lower they lie, and their ink.
    private static readonly double[] ShadeRings = [2.5, 1.5, 0.5];
    private const double ShadeDown = 1;
    private static readonly SolidColorBrush ShadeInk = Ink(0x1B, 0x03, 0x04, 0x0C);

    private static SolidColorBrush Ink(byte a, byte r, byte g, byte b)
    {
        var ink = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        ink.Freeze();
        return ink;
    }

    /// Where on a line `length` long the handle's middle lies for `share` (0–1), from the end it fills from.
    public static double At(double share, double length, SliderSize size) => size.Along / 2 + Math.Max(0, length - size.Along) * share;

    /// The share a point `at` that far from that end stands for.
    public static double Share(double at, double length, SliderSize size) => Math.Clamp((at - size.Along / 2) / Math.Max(1, length - size.Along), 0, 1);

    /// The line along the middle of `room`, filled from its start to `share`.
    public static void Draw(DrawingContext dc, Rect room, bool upright, double share, SliderSize size, Brush fill, Brush rest, Brush handle)
    {
        if (UiStyle.Lit)
        {
            LiquidPaint.Rest(dc, room, upright, share, size, fill, rest, handle, Theme.P);
            return;
        }
        double length = upright ? room.Height : room.Width, at = At(share, length, size), half = size.Along / 2 + size.Gap;
        Piece(dc, room, upright, 0, at - half, size, fill);
        Piece(dc, room, upright, at + half, length, size, rest);
        Handle(dc, room, upright, at, size, handle);
    }

    /// The same filled between two handles.
    public static void Between(DrawingContext dc, Rect room, double from, double to, SliderSize size, Brush fill, Brush rest, Brush handle)
    {
        if (UiStyle.Lit)
        {
            LiquidPaint.Between(dc, room, from, to, size, fill, rest, Theme.P);
            return;
        }
        double low = At(from, room.Width, size), high = At(to, room.Width, size), half = size.Along / 2 + size.Gap;
        Piece(dc, room, false, 0, low - half, size, rest);
        Piece(dc, room, false, low + half, high - half, size, fill);
        Piece(dc, room, false, high + half, room.Width, size, rest);
        Handle(dc, room, false, low, size, handle);
        Handle(dc, room, false, high, size, handle);
    }

    /// The line with no handle, for one that sets nothing now.
    public static void Off(DrawingContext dc, Rect room, bool upright, SliderSize size, Brush rest) =>
        Piece(dc, room, upright, 0, upright ? room.Height : room.Width, size, rest);

    internal static void Piece(DrawingContext dc, Rect room, bool upright, double from, double to, SliderSize size, Brush ink)
    {
        if (to - from < size.Bar) return; // no room for its two round ends
        double middle = upright ? room.X + room.Width / 2 : room.Y + room.Height / 2, round = size.Bar / 2;
        var at = upright
            ? new Rect(middle - round, room.Bottom - to, size.Bar, to - from)
            : new Rect(room.X + from, middle - round, to - from, size.Bar);
        dc.DrawRoundedRectangle(ink, null, at, round, round);
    }

    internal static void Handle(DrawingContext dc, Rect room, bool upright, double at, SliderSize size, Brush ink)
    {
        double round = Math.Min(size.Across, size.Along) / 2;
        var middle = upright ? new Point(room.X + room.Width / 2, room.Bottom - at) : new Point(room.X + at, room.Y + room.Height / 2);
        var box = upright ? new Size(size.Across, size.Along) : new Size(size.Along, size.Across);
        var place = new Rect(middle.X - box.Width / 2, middle.Y - box.Height / 2, box.Width, box.Height);
        if (size.Shade)
        {
            foreach (double past in ShadeRings)
            {
                var ring = Rect.Inflate(place, past, past);
                ring.Offset(0, ShadeDown);
                dc.DrawRoundedRectangle(ShadeInk, null, ring, round + past, round + past);
            }
        }
        dc.DrawRoundedRectangle(ink, null, place, round, round);
    }
}
