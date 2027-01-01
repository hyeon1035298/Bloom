using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The colours of what lies on the frozen screen: dark planes with their inks in the light theme too, since the dimmed
/// screen is under them, and the accent as the dark theme has it (the light one's is too deep to be seen there). The
/// accent is copied as values: the live palette's brushes belong to the application's own thread.
internal sealed record DrawTheme(Color Accent, Color AccentInk)
{
    public static DrawTheme Capture()
    {
        var accent = Accents.Swatch(Accents.Current, dark: true);
        return new(accent, Palette.InkOn(accent, dark: true));
    }

    /// The plain recording bar follows the frozen screen, including when the app is light.
    /// Keep the same primary buttons and focus colours as a dark window.
    public static Palette Recording()
    {
        var ink = new Palette();
        ink.Apply(true, Accents.Current);
        ink.Popup.Color = Plane.Color;
        ink.PopupLine.Color = PlaneEdge.Color;
        ink.Text.Color = Bright.Color;
        ink.TextDim.Color = Named.Color;
        ink.TextFaint.Color = Tool.Color;
        ink.Line.Color = Rule.Color;
        ink.Hover.Color = Hover.Color;
        ink.TileOn.Color = Chosen.Color;
        return ink;
    }

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => Brush(Color.FromArgb(a, r, g, b));

    /// The dimmed screen around the area.
    public static readonly SolidColorBrush Shade = Brush(0x70, 0x03, 0x04, 0x08);

    /// The bar's planes, their edge and the lines between groups.
    public static readonly SolidColorBrush Plane = Brush(0xF5, 0x24, 0x26, 0x2B), PlaneEdge = Brush(0x14, 0xFA, 0xFA, 0xFA), Rule = Brush(0x1F, 0xFA, 0xFA, 0xFA);

    /// The words and icons of the bar: chosen, a button with a name, a tool, one that has nothing to do now.
    public static readonly SolidColorBrush Bright = Brush(0xFF, 0xEC, 0xED, 0xEE), Named = Brush(0xFF, 0xCB, 0xCC, 0xD6), Tool = Brush(0xFF, 0xA6, 0xA8, 0xB6),
        Off = Brush(0xFF, 0x5B, 0x5C, 0x62);

    /// The plane behind a button under the pointer, and behind a chosen one.
    public static readonly SolidColorBrush Hover = PlaneEdge, Chosen = Brush(0xFF, 0x45, 0x48, 0x52);

    public static readonly SolidColorBrush PictureEdge = Brush(0x40, 0xFA, 0xFA, 0xFA);

    public const double LabelHeight = 28, LabelSize = TextSize.Aside, LabelInset = 10;

    /// The area's handles, light with a dark hairline, so they show on any picture.
    public static readonly SolidColorBrush Handle = Brush(0xFF, 0xF0, 0xF0, 0xF2), HandleEdge = Brush(0x8C, 0x14, 0x14, 0x18);
}
