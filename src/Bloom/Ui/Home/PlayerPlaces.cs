using System;
using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// Where the pieces of 플레이어 stand on its plate: the cover, up to three lines of words, and the keys. Low it is a strip,
/// higher the cover is as high as the plate with the words beside it, and on a narrow plate the cover is over the words.
/// `TitleAt`, `SecondAt` and `ThirdAt` are the middles of their lines, the keys are told by their own; null: there is no room
/// for it.
internal readonly record struct PlayerPlaces(Rect Cover, double Corner, Rect Words, double TitleSize, double TitleAt, double SecondAt, double? ThirdAt, Point? Previous, Point Toggle, Point? Next, bool Seated)
{
    /// What takes a press on a key, and the seat of the middle one where it has one.
    public const double Press = 28, Seat = 40;

    /// The icons: play's, and those beside it in a strip and else.
    public const double ToggleSize = 16, SkipLow = 15, Skip = 16;

    /// Under these heights it is a strip, and a line with a larger cover; from the last one on the words are the large ones.
    private const double LowUnder = 90, LineUnder = 130, LargeFrom = 160;

    /// A plate under this width has no room for the keys beside the words.
    private const double NarrowUnder = 256;

    /// From this width on a strip has the key for the next song and that for the last one, and a line the latter.
    private const double NextFrom = 220, PreviousFrom = 260, LinePreviousFrom = 330;

    /// From the plate's edges to a large cover, what stays free of the words at the end, and before the keys.
    private const double In = 12, End = 18, BeforeKeys = 6;

    /// The narrowest plate it has a design for.
    public const double Least = 178; // the right edge of the next glyph in Small

    /// The heights it has a design for.
    public static HomeSpec Size => HomeSpec.Between(1, 6, 2, Least, 2).UpTo(6);

    public static PlayerPlaces Of(Size plate)
    {
        bool narrow = plate.Width < NarrowUnder;
        return plate.Height < LowUnder ? Strip(plate)
            : plate.Height < LineUnder ? narrow ? Small(plate) : Line(plate)
            : narrow ? Stacked(plate) : Large(plate);
    }

    private static Rect Between(double left, double right) => new(left, 0, Math.Max(0, right - left), 0);

    private static PlayerPlaces Strip(Size plate)
    {
        const double cover = 36, words = 70, apart = 14, up = 9.5;
        double middle = plate.Height / 2, x = plate.Width - HomeSpot.Side;
        Point? next = null, previous = null;
        if (plate.Width >= NextFrom)
        {
            next = new Point(x - SkipLow / 2, middle);
            x -= SkipLow + apart;
        }
        var toggle = new Point(x - ToggleSize / 2, middle);
        x -= ToggleSize + apart;
        if (plate.Width >= PreviousFrom) previous = new Point(x - SkipLow / 2, middle);
        double first = (previous ?? toggle).X - Press / 2;
        return new(new Rect(HomeSpot.Side, middle - cover / 2, cover, cover), 7, Between(words, first - BeforeKeys), 14, middle - up, middle + up, null, previous, toggle, next, false);
    }

    private static PlayerPlaces Line(Size plate)
    {
        const double cover = 72, words = 98, apart = 14, up = 11, down = 10;
        double middle = plate.Height / 2, next = plate.Width - End - Skip / 2, toggle = next - Skip / 2 - apart - Seat / 2, previous = toggle - Seat / 2 - apart - Skip / 2;
        bool both = plate.Width >= LinePreviousFrom;
        double first = both ? previous - Press / 2 : toggle - Seat / 2;
        return new(new Rect(In, middle - cover / 2, cover, cover), 9, Between(words, first - BeforeKeys), 15, middle - up, middle + down, null,
            both ? new Point(previous, middle) : null, new Point(toggle, middle), new Point(next, middle), true);
    }

    /// The cover of a line, and what is beside it there in two lines of its own.
    private static PlayerPlaces Small(Size plate)
    {
        const double cover = 72, words = 98, step = 32, title = 26, second = 45, up = 22;
        double keys = plate.Height - up, first = words - (Press - Skip) / 2 + Press / 2;
        return new(new Rect(In, (plate.Height - cover) / 2, cover, cover), 9, Between(words, plate.Width - In), 14, title, second, null,
            new Point(first, keys), new Point(first + step, keys), new Point(first + 2 * step, keys), false);
    }

    private static PlayerPlaces Large(Size plate)
    {
        const double least = 108, beside = 230, from = 18, apart = 16;
        double cover = Math.Max(least, Math.Min(plate.Height - 2 * In, plate.Width - beside)), words = In + cover + from;
        double keys = plate.Height - In - Seat / 2, previous = words + Skip / 2, toggle = previous + Skip / 2 + apart + Seat / 2, next = toggle + Seat / 2 + apart + Skip / 2;
        var (title, titleAt, second, third) = plate.Height < LargeFrom ? (16.0, 27.0, 47.0, 0.0) : (20.0, 30.0, 53.0, 71.0);
        // the third line only where the keys leave it room
        return new(new Rect(In, In, cover, cover), 9, Between(words, plate.Width - End), title, titleAt, second, third > 0 && keys - Seat / 2 > third + In ? third : null,
            new Point(previous, keys), new Point(toggle, keys), new Point(next, keys), true);
    }

    /// The cover over the words, and the keys under them in the middle.
    private static PlayerPlaces Stacked(Size plate)
    {
        const double under = 96, least = 36, side = 14, title = 17, second = 36, foot = 25, step = 44;
        double cover = Math.Clamp(plate.Height - under, least, plate.Width - 2 * In), middle = plate.Width / 2, keys = plate.Height - foot;
        return new(new Rect(In, In, cover, cover), 9, Between(side, plate.Width - side), 14, In + cover + title, In + cover + second, null,
            new Point(middle - step, keys), new Point(middle, keys), new Point(middle + step, keys), false);
    }
}
