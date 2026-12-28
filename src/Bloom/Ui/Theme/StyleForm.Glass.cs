using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// 글래스: a window is a frame of clear glass, and what is read lies on cards inside it. Controls are round, those on the
/// frame itself pieces of the same glass; a corner inside another follows it. Its light comes from the upper left. The
/// frost holds what is behind to a range the words can be read on, so little tint is needed over it.
internal sealed partial record StyleForm
{
    private static readonly StyleForm Glass = new(
        Corners: new(Window: 36, Small: 32, Panel: 28, Card: 20, Outer: 20, Raised: 14, Tile: 33, Block: 20, Field: 20, Menu: 18, Row: 14, Key: 7, Press: 0.5, Seat: 0.5, App: 0.28),
        Words: new(Title: FontWeights.SemiBold, TitleFull: true, Figure: FontWeights.SemiBold),
        Bands: new(Lines: false, Melt: 13, Card: true),
        Switch: new(Wide: 46, Tall: 24, Corner: 12, Inset: 3, KnobWide: 24, KnobCorner: 9),
        Slider: new(Across: 26, Along: 16, Bar: 4, Gap: 4, Shade: true),
        System: new(Edge: 12, Gap: 8, Row: 56, Apart: 6),
        Dark: Clear(new(
            Tint: Color.FromArgb(0x8F, 0x14, 0x15, 0x1B),
            Rim: [new(0, White(0x6B)), new(0.34f, White(0x1F)), new(0.66f, White(0x14)), new(1, White(0x42))],
            Active: [new(Night, 0.42f, 30, 70), new(Night, 0.24f, 6, 16)],
            Idle: [new(Night, 0.24f, 15, 35), new(Night, 0.16f, 4, 10)],
            Notice: [new(Night, 0.30f, 6, 18)],
            Menu: [new(Night, 0.46f, 18, 44), new(Night, 0.24f, 2, 8)],
            Frost: new(Black: 0.06f, White: 0.44f, Bend: 0.55f, Saturation: 2.2f),
            See: new(Give: 0.45, Frost: new(Black: 0.06f, White: 0.44f, Bend: 0.55f, Saturation: 2.2f), Bare: 1.85, Card: 0.464)),
            new(Top: White(0x2B), Foot: White(0x17), TopOver: White(0x3D), FootOver: White(0x26), Rim: White(0x21), Light: White(0x33), Shadow: [new(Night, 0.18f, 2, 8)])),
        Light: Clear(new(
            Tint: Color.FromArgb(0x8A, 0xF6, 0xF6, 0xF9),
            Rim: [new(0, White(0xF2)), new(0.4f, White(0x73)), new(0.66f, White(0x66)), new(1, White(0xCC))],
            Active: [new(Dusk, 0.20f, 30, 70), new(Dusk, 0.10f, 6, 16)],
            Idle: [new(Dusk, 0.12f, 15, 35), new(Dusk, 0.07f, 4, 10)],
            Notice: [new(Dusk, 0.13f, 6, 18)],
            Menu: [new(Dusk, 0.20f, 18, 44), new(Dusk, 0.10f, 2, 8)],
            Frost: new(Black: 0.56f, White: 0.985f, Bend: 1.2f, Saturation: 2.4f),
            See: new(Give: 0.41, Frost: new(Black: 0.56f, White: 0.985f, Bend: 1.2f, Saturation: 2.4f), Bare: 1.635, Card: 0.564)),
            new(Top: White(0xDB), Foot: White(0x9E), TopOver: White(0xF5), FootOver: White(0xCC), Rim: White(0xD9), Light: White(0x00), Shadow: [new(Dusk, 0.13f, 2, 9)])));

    private static Color White(byte alpha) => Color.FromArgb(alpha, 0xFA, 0xFA, 0xFA);

    /// With the light on the rim falling from the upper left to the lower right, and `piece` for what floats on the frame.
    private static GlassLook Clear(GlassLook look, GlassPiece piece) => look with { RimFrom = new(0.3, 0), RimTo = new(0.7, 1), Piece = piece };
}
