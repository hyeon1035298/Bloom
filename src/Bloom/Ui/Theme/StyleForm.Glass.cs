using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// 글래스: a window is a frame of clear glass, and what is read lies on cards inside it. Controls are round, those on the
/// frame itself pieces of the same glass; a corner inside another follows it. Its light comes from the upper left. The
/// frost holds what is behind to a range the words can be read on, so little tint is needed over it.
internal sealed partial record StyleForm
{
    private static readonly StyleForm Glass = new(
        Corners: new(Window: 18, Small: 16, Panel: 16, Card: 13, Outer: 13, Raised: 10, Tile: 12, Block: 13, Field: 17, Menu: 13, Row: 8, Key: 4, Press: 0.24, Seat: 0.26, App: 0.23),
        Words: new(Title: FontWeights.SemiBold, TitleFull: false, Figure: FontWeights.Medium),
        Bands: new(Lines: false, Melt: 13, Card: true),
        Switch: new(Wide: 32, Tall: 20, Corner: 10, Inset: 2, KnobWide: 16, KnobCorner: 8),
        Slider: new(Across: 14, Along: 14, Bar: 4, Gap: 0),
        System: new(Edge: 12, Gap: 8, Row: 56, Apart: 6),
        Dark: Clear(new(
            Tint: Color.FromArgb(0x8F, 0x19, 0x1A, 0x1F),
            Rim: [new(0, White(0x70)), new(0.27f, White(0x22)), new(0.68f, White(0x0F)), new(1, White(0x3A))],
            Active: [new(Night, 0.42f, 30, 70), new(Night, 0.24f, 6, 16)],
            Idle: [new(Night, 0.24f, 15, 35), new(Night, 0.16f, 4, 10)],
            Notice: [new(Night, 0.30f, 6, 18)],
            Menu: [new(Night, 0.46f, 18, 44), new(Night, 0.24f, 2, 8)],
            Frost: new(Black: 0.055f, White: 0.42f, Bend: 0.62f, Saturation: 1.85f),
            See: new(Give: 0.45, Frost: new(Black: 0.055f, White: 0.42f, Bend: 0.62f, Saturation: 1.85f), Bare: 1.85, Card: 0.464)),
            new(Top: White(0x2B), Foot: White(0x17), TopOver: White(0x3D), FootOver: White(0x26), Rim: White(0x21), Light: White(0x33), Shadow: [new(Night, 0.18f, 2, 8)])),
        Light: Clear(new(
            Tint: Color.FromArgb(0x8A, 0xF1, 0xF2, 0xF5),
            Rim: [new(0, White(0xFA)), new(0.32f, White(0x87)), new(0.68f, White(0x52)), new(1, White(0xC2))],
            Active: [new(Dusk, 0.20f, 30, 70), new(Dusk, 0.10f, 6, 16)],
            Idle: [new(Dusk, 0.12f, 15, 35), new(Dusk, 0.07f, 4, 10)],
            Notice: [new(Dusk, 0.13f, 6, 18)],
            Menu: [new(Dusk, 0.20f, 18, 44), new(Dusk, 0.10f, 2, 8)],
            Frost: new(Black: 0.58f, White: 0.985f, Bend: 1.15f, Saturation: 1.90f),
            See: new(Give: 0.41, Frost: new(Black: 0.58f, White: 0.985f, Bend: 1.15f, Saturation: 1.90f), Bare: 1.65, Card: 0.564)),
            new(Top: White(0xDB), Foot: White(0x9E), TopOver: White(0xF5), FootOver: White(0xCC), Rim: White(0xD9), Light: White(0x00), Shadow: [new(Dusk, 0.13f, 2, 9)])));

    // Keep these adjacent: field ordering across partial files is unspecified.
    private static readonly StyleForm Liquid = Flowing(Glass);

    private static Color White(byte alpha) => Color.FromArgb(alpha, 0xFA, 0xFA, 0xFA);

    /// With the light on the rim falling from the upper left to the lower right, and `piece` for what floats on the frame.
    private static GlassLook Clear(GlassLook look, GlassPiece piece) => look with { RimFrom = new(0.23, 0), RimTo = new(0.77, 1), Piece = piece };
}
