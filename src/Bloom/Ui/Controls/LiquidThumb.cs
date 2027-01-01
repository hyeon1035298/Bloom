using System;
using System.Windows;
using System.Windows.Media;
using Vector4 = System.Numerics.Vector4;

namespace Bloom.Ui;

/// A slider's handle in the lit style: small and solid until the pointer or the keyboard is on it, then clear glass that
/// shows the line under it bent (LiquidPaint), larger while it is held. The value and the line's filled end are where they
/// were put at once. Only the glass comes after them, drawn out while it does. In the other styles it does nothing.
internal sealed class LiquidThumb
{
    /// How far it is open under the pointer. Held is 1, and by here it is all glass.
    private const double Pointed = 0.72;

    /// The glass as parts of the style's handle, under the pointer and held.
    private const double PointedAlong = 26.0 / 14, HeldAlong = 32.0 / 14, PointedAcross = 20.0 / 14, HeldAcross = 22.0 / 14;

    /// How far behind a drag it stays at most, and how much longer and lower (to either side) it is that far behind.
    private const double Trail = 6, Longer = 6, Lower = 1.5;

    /// How far it goes past the line's ends, beside which its value may be written, and past the sides of a low one's place.
    private const double PastEnd = 2, PastSide = 4;

    private readonly FrameworkElement owner;
    private readonly MotionTrack track = new();
    private double open, target;
    private double lag; // from the handle's place to the middle of the glass, along the line
    private bool held, keyed;

    public LiquidThumb(FrameworkElement owner)
    {
        this.owner = owner;
        // transparency and the contrast theme decide whether there is glass, and neither is a change of style
        owner.Loaded += (_, _) =>
        {
            Theme.Changed -= Restyle;
            Theme.Changed += Restyle;
        };
        owner.Unloaded += (_, _) =>
        {
            Theme.Changed -= Restyle;
            held = keyed = false;
            Close();
        };
    }

    /// It is dragged.
    public bool Held
    {
        set
        {
            held = value;
            Refresh();
        }
    }

    /// The keyboard came to it by a key, or left it.
    public bool Keyed
    {
        set
        {
            keyed = value;
            Refresh();
        }
    }

    /// As open as what is on it asks for.
    public void Refresh()
    {
        if (!UiStyle.Lit)
        {
            Close();
            return;
        }
        double to = !owner.IsEnabled ? 0 : held ? 1 : keyed || owner.IsMouseOver ? Pointed : 0;
        if (to == target) return;
        target = to;
        Settle();
    }

    public void Restyle()
    {
        Refresh();
        owner.InvalidateVisual();
    }

    /// The handle went `by` along the line. A press takes the glass all the way there, a drag or a key leaves it a little
    /// behind.
    public void Follow(double by, bool press)
    {
        if (target == 0 || by == 0) return;
        double most = press ? double.PositiveInfinity : Math.Max(Trail, Math.Abs(lag));
        lag = Math.Clamp(lag - by, -most, most);
        Settle();
    }

    public void Draw(DrawingContext dc, Rect room, bool upright, double share, SliderSize size, Brush fill, Brush rest, Brush handle, Palette p)
    {
        double length = upright ? room.Height : room.Width;
        if ((open <= 0 && lag == 0) || length < size.Along)
        {
            LiquidPaint.Rest(dc, room, upright, share, size, fill, rest, handle, p);
            return;
        }
        double clear = Math.Min(1, open / Pointed);
        clear *= clear * (3 - 2 * clear);
        var lens = Lens(room, upright, share, size);
        LiquidPaint.Glass(dc, room, upright, lens, share, size, fill, rest, handle, clear, p);
    }

    private LiquidLens Lens(Rect room, bool upright, double share, SliderSize size)
    {
        var (length, across) = upright ? (room.Height, room.Width) : (room.Width, room.Height);
        // between the handle's own two ends, also where the line got shorter under it
        double middle = Math.Clamp(SliderLine.At(share, length, size) + lag, SliderLine.At(0, length, size), SliderLine.At(1, length, size));
        double drawn = Math.Min(1, Math.Abs(lag) / Trail) * Math.Min(1, open / Pointed);
        double along = Grown(size.Along, size.Along * PointedAlong, size.Along * HeldAlong) + Longer * drawn;
        double half = Grown(size.Across * LiquidPaint.RestAcross / 2, Whole(size.Across * PointedAcross), Whole(size.Across * HeldAcross)) - Lower * drawn;
        // at an end it is pressed together rather than pushed off it
        double from = Math.Max(middle - along / 2, -PastEnd), to = Math.Min(middle + along / 2, length + PastEnd);
        half = Math.Min(half, (to - from) / 2);
        return new LiquidLens(from, to, half, size.Bar / 2, 1 + 0.3 * open, LiquidPaint.Climbs(from), LiquidPaint.Climbs(length - to));

        // half of `wide`, with its long edges on whole pixels, where they are one sharp line
        double Whole(double wide)
        {
            double pixels = VisualTreeHelper.GetDpi(owner).PixelsPerDip * Theme.Scale, centre = across / 2;
            return centre - Math.Round((centre - Math.Min(wide / 2, centre + PastSide)) * pixels) / pixels;
        }
    }

    private double Grown(double rest, double pointed, double whole) => open <= Pointed
        ? rest + (pointed - rest) * open / Pointed
        : pointed + (whole - pointed) * (open - Pointed) / (1 - Pointed);

    /// Without motion it is there at once (MotionTrack).
    private void Settle()
    {
        double to = target;
        track.Settle(owner, new Vector4((float)lag, (float)(open - to), 0, 0), at =>
        {
            (lag, open) = (at.X, Math.Clamp(to + at.Y, 0, 1));
            owner.InvalidateVisual();
        }, Motion.Quick);
    }

    private void Close()
    {
        if (open == 0 && target == 0 && lag == 0) return;
        track.Stop();
        open = target = lag = 0;
        owner.InvalidateVisual();
    }
}
