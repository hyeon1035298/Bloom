using System.Windows;
using System.Windows.Media;
using Bloom.Native;

namespace Bloom.Ui;

/// The reading surface is continuous; only interactive controls curve into capsules.
/// None of these changes writes to a home page.
internal sealed partial record StyleForm
{
    private static StyleForm Flowing(StyleForm glass) => glass with
    {
        Corners = glass.Corners with { Window = 23, Small = 19, Panel = 19, Card = 16, Outer = 16, Raised = 12, Field = 18, Press = .5, Seat = .5 },
        Words = glass.Words with { TitleFull = true, Figure = FontWeights.SemiBold },
        Dark = Transmitted(glass.Dark, true),
        Light = Transmitted(glass.Light, false),
    };

    private static GlassLook Transmitted(GlassLook basis, bool dark)
    {
        var frost = dark
            ? new GlassFrost(Black: .035f, White: .41f, Bend: .82f, Saturation: 1f)
            : new GlassFrost(Black: .595f, White: .985f, Bend: 1.18f, Saturation: 1f);
        return basis with
        {
            Tint = dark ? Color.FromArgb(0x8F, 0x11, 0x11, 0x11) : Color.FromArgb(0x8A, 0xF7, 0xF7, 0xF7),
            UniformTint = true,
            Rim = dark
                ? [new(0, White(0x97)), new(.26f, White(0x28)), new(.63f, White(0x12)), new(1, White(0x58))]
                : [new(0, White(0xFA)), new(.28f, White(0xB7)), new(.70f, White(0x58)), new(1, White(0xDA))],
            RimFrom = new(.14, 0),
            RimTo = new(.86, 1),
            Frost = frost,
            See = basis.See with { Frost = frost },
        };
    }
}
