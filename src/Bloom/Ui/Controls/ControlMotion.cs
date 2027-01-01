using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// Timings in milliseconds on the shared MotionTrack clock.
internal static class ControlMotion
{
    internal const double PressMs = 120, PressScale = 0.97;
    internal const double GlideMs = 220, LeadMs = 160;
    internal const double TravelMs = 260, StretchMs = 160, FillMs = 200;

    internal static double Ease(double t) => Cubic(t, .25, .9, .3);
    internal static double Knob(double t) => Cubic(t, .22, 1, .36);
    internal static double Fill(double t) => Cubic(t, .25, .1, .25);

    // Time is the curve's x coordinate, not its parameter. All three curves finish horizontally.
    private static double Cubic(double time, double x1, double y1, double x2)
    {
        if (time <= 0 || time >= 1) return Math.Clamp(time, 0, 1);
        static double At(double t, double a, double b) => 3 * t * (1 - t) * ((1 - t) * a + t * b) + t * t * t;
        double low = 0, high = 1;
        for (int i = 0; i < 18; i++)
        {
            double mid = (low + high) / 2;
            if (At(mid, x1, x2) < time) low = mid;
            else high = mid;
        }
        return At((low + high) / 2, y1, 1);
    }

    internal static double Between(double from, double to, double t) => t >= 1 ? to : from + (to - from) * t;

    internal static Rect Thumb(Rect from, Rect to, double elapsed)
    {
        if (elapsed <= 0) return from;
        if (elapsed >= TravelMs) return to;
        return new Rect(Between(from.X, to.X, Knob(elapsed / TravelMs)), to.Y,
            Between(from.Width, to.Width, Knob(elapsed / StretchMs)), to.Height);
    }

    // Redirect both edges from the same displayed rectangle, even when the widths differ.
    internal static Rect Slide(Rect from, Rect to, double t)
    {
        if (t <= 0) return from;
        if (t >= 1) return to;
        double trail = Ease(t), lead = Ease(t * GlideMs / LeadMs);
        bool right = to.Left >= from.Left;
        double left = Between(from.Left, to.Left, right ? trail : lead);
        double end = Between(from.Right, to.Right, right ? lead : trail);
        return new Rect(left, Between(from.Y, to.Y, trail), Math.Max(0, end - left), Between(from.Height, to.Height, trail));
    }

    // Interpolate visible ink, not the RGB of a fully transparent brush.
    internal static Color Mix(Color from, Color to, double t)
    {
        double a = from.A * (1 - t), b = to.A * t;
        if (a + b == 0) return to;
        byte Channel(byte x, byte y) => (byte)Math.Round((a * x + b * y) / (a + b));
        return Color.FromArgb((byte)Math.Round(a + b), Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }
}
