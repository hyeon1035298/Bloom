using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The default style: tiles that fit together in a round window, their own corners small but for the ones that lie
/// in the window's, and what is pressed a little rounder than they are. Its glass is nearly solid too, a hint of what is
/// behind until the user asks for more.
internal sealed partial record StyleForm
{
    /// The colour of the shadows, in the dark theme and in the light one.
    private static Color Night => Color.FromRgb(0x03, 0x04, 0x0C);
    private static Color Dusk => Color.FromRgb(0x2A, 0x2F, 0x52);

    private static readonly StyleForm Default = new(
        Corners: new(Window: 22, Small: 22, Panel: 22, Card: 6, Outer: 16, Raised: 9, Tile: 9, Block: 12, Field: 12, Menu: 14, Row: 9, Key: 6, Press: 0.27, Seat: 0.27, App: 0.27),
        Words: new(Title: FontWeights.Normal, TitleFull: false, Figure: FontWeight.FromOpenTypeWeight(350)),
        Bands: new(Lines: true, Melt: 0),
        Switch: new(Wide: 42, Tall: 24, Corner: 8, Inset: 3, KnobWide: 18, KnobCorner: 5),
        Slider: new(Across: 14, Along: 14, Bar: 4, Gap: 3),
        System: new(Edge: 8, Gap: 4, Row: 54),
        Dark: new(
            Tint: Color.FromArgb(0xF5, 0x12, 0x13, 0x16),
            Rim: Rim(0x10, 0x10, 0x09, 0x09),
            Active: [new(Night, 0.46f, 34, 62), new(Night, 0.24f, 6, 14)],
            Idle: [new(Night, 0.28f, 17, 31), new(Night, 0.16f, 4, 10)],
            Notice: [new(Night, 0.28f, 6, 18)],
            Menu: [new(Night, 0.46f, 18, 44), new(Night, 0.24f, 2, 8)],
            Frost: new(Black: 0, White: 0.956f, Bend: 1, Saturation: 1.25f),
            See: new(Give: 0.10, Frost: new(Black: 0, White: 0.956f, Bend: 1, Saturation: 1.25f), Bare: 0.85, Card: 0.4)),
        Light: new(
            Tint: Color.FromArgb(0xF7, 0xEC, 0xEC, 0xEF),
            Rim: Rim(0x8D, 0x8B, 0x50, 0x4E),
            Active: [new(Dusk, 0.20f, 34, 62), new(Dusk, 0.10f, 6, 14)],
            Idle: [new(Dusk, 0.12f, 17, 31), new(Dusk, 0.07f, 4, 10)],
            Notice: [new(Dusk, 0.12f, 6, 18)],
            Menu: [new(Dusk, 0.20f, 18, 44), new(Dusk, 0.10f, 2, 8)],
            Frost: new(Black: 0, White: 1, Bend: 1, Saturation: 1.19f),
            See: new(Give: 0.10, Frost: new(Black: 0.61f, White: 1, Bend: 1, Saturation: 1.19f), Bare: 0.86, Card: 0.4)));

    /// A rim of off-white, as opaque at the top, under the bend of the upper corners, over that of the lower ones and at the
    /// bottom.
    private static GlassStop[] Rim(byte top, byte upper, byte lower, byte bottom)
    {
        static Color Light(byte alpha) => Color.FromArgb(alpha, 0xFA, 0xFA, 0xFA);
        return [new(0, Light(top)), new(0.1f, Light(upper)), new(0.9f, Light(lower)), new(1, Light(bottom))];
    }
}
