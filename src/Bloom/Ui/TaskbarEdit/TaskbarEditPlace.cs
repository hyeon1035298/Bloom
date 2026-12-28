using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ui;

/// Where 작업표시줄 꾸미기's card and the − of the part being changed go: the arithmetic alone.
internal static class TaskbarEditPlace
{
    /// How far the − stands out past its part's upper right corner where nothing is beside it.
    internal const double Out = 7;

    /// The card, as large as `need`, in the room beside the taskbar (`free`): against the taskbar's side of it, with its
    /// middle on `across`'s, kept in that room; one too high for it goes over its lower end, so that the card's first line
    /// is there. `edge`: 1 top, 2 bottom, 3 left, 4 right.
    public static Rect Card(int edge, Rect free, Rect across, Size need)
    {
        double Middle(double middle, double size, double from, double to) => Math.Clamp(middle - size / 2, from, Math.Max(from, to - size));
        double x = edge switch
        {
            3 => free.Left,
            4 => free.Right - need.Width,
            _ => Middle(across.X + across.Width / 2, need.Width, free.Left, free.Right),
        };
        double y = edge switch
        {
            1 => free.Top,
            3 or 4 => Middle(across.Y + across.Height / 2, need.Height, free.Top, free.Bottom),
            _ => Math.Max(free.Top, free.Bottom - need.Height),
        };
        return new Rect(x, y, need.Width, need.Height);
    }

    /// The −, `across` wide and high, at the upper right corner of `part`: past it by Out, but not over one of the
    /// `others` and not out of `room` (the screen's part the outlines are drawn on).
    public static Point Minus(Rect part, IEnumerable<Rect> others, Rect room, double across)
    {
        double right = part.Right + Out, top = part.Top - Out;
        foreach (var other in others)
        {
            bool beside = other.Top < top + across && other.Bottom > top, above = other.Left < right && other.Right > right - across;
            if (beside && other.Left >= part.Right - 1 && other.Left < right) right = Math.Max(part.Right, other.Left);
            else if (above && other.Bottom <= part.Top + 1 && other.Bottom > top) top = Math.Min(part.Top, other.Bottom);
        }
        return new Point(Math.Clamp(right - across, room.Left, Math.Max(room.Left, room.Right - across)), Math.Clamp(top, room.Top, Math.Max(room.Top, room.Bottom - across)));
    }
}
