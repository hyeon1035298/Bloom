using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// The default style: tiles that fit together in a round window, their own corners small but for the ones that lie
/// in the window's, and what is pressed a little rounder than they are. Its glass is the calmest of the styles': a hint
/// of what is behind at the usual transparency, and once the user asks for more, as much of it as the AIs' colours and
/// the accent can take on the bare glass over the window behind that is hardest on them (a white one in the dark theme,
/// a black one in the light). The light theme has less to give there, so its tint thins less.
internal sealed partial record StyleForm
{
    /// The colour of the shadows, in the dark theme and in the light one.
    private static Color Night => Color.FromRgb(0x03, 0x04, 0x0C);
    private static Color Dusk => Color.FromRgb(0x2A, 0x2F, 0x52);

    private static readonly StyleForm Default = new(
        Corners: new(Window: 13, Small: 13, Panel: 14, Card: 12, Outer: 12, Raised: 10, Tile: 10, Block: 12, Field: 16, Menu: 12, Row: 7, Key: 4, Press: 0.22, Seat: 0.25, App: 0.23),
        Words: new(Title: FontWeights.SemiBold, TitleFull: false, Figure: FontWeights.Medium),
        Bands: new(Lines: true, Melt: 0),
        Switch: new(Wide: 32, Tall: 20, Corner: 10, Inset: 2, KnobWide: 16, KnobCorner: 8),
        Slider: new(Across: 14, Along: 14, Bar: 4, Gap: 0),
        System: new(Edge: 8, Gap: 4, Row: 54),
        Dark: new(
            Tint: Color.FromArgb(0xE6, 0x12, 0x12, 0x14),
            Rim: Rim(0x10, 0x10, 0x09, 0x09),
            Active: [new(Night, 0.46f, 34, 62), new(Night, 0.24f, 6, 14)],
            Idle: [new(Night, 0.28f, 17, 31), new(Night, 0.16f, 4, 10)],
            Notice: [new(Night, 0.28f, 6, 18)],
            Menu: [new(Night, 0.46f, 18, 44), new(Night, 0.24f, 2, 8)],
            Frost: new(Black: 0, White: 0.956f, Bend: 1, Saturation: 1.25f),
            See: new(Give: 0.23, Frost: new(Black: 0, White: 0.956f, Bend: 1, Saturation: 1.25f), Bare: 0.88, Card: 0.4)),
        Light: new(
            Tint: Color.FromArgb(0xE6, 0xF9, 0xF9, 0xF9),
            Rim: Rim(0x8D, 0x8B, 0x50, 0x4E),
            Active: [new(Dusk, 0.20f, 34, 62), new(Dusk, 0.10f, 6, 14)],
            Idle: [new(Dusk, 0.12f, 17, 31), new(Dusk, 0.07f, 4, 10)],
            Notice: [new(Dusk, 0.12f, 6, 18)],
            Menu: [new(Dusk, 0.20f, 18, 44), new(Dusk, 0.10f, 2, 8)],
            Frost: new(Black: 0, White: 1, Bend: 1, Saturation: 1.19f),
            See: new(Give: 0.10, Frost: new(Black: 0, White: 1, Bend: 1, Saturation: 1.19f), Bare: 0.93, Card: 0.4)));

    /// A rim of off-white, as opaque at the top, under the bend of the upper corners, over that of the lower ones and at the
    /// bottom.
    private static GlassStop[] Rim(byte top, byte upper, byte lower, byte bottom)
    {
        static Color Light(byte alpha) => Color.FromArgb(alpha, 0xFA, 0xFA, 0xFA);
        return [new(0, Light(top)), new(0.1f, Light(upper)), new(0.9f, Light(lower)), new(1, Light(bottom))];
    }
}
