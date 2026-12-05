using System;
using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's glass for one theme, from the approved frame (docs/drafts/dew-style-frames/v3, direction B, tokens under
/// [data-dir="b"]): the frosted fill over the glass (--gl), the capsule's raised field (--field), the dark outer line
/// (--edge), the rim (--rim: bright at the top, three stops down the piece) and the shadows: a window in use
/// (--shadow), one not in use (--shadow-in), the floating search capsule (--shadow-cap) and a menu (the window's at its
/// darkness, shorter: a popup holds its shadow inside it, so the room round it stays small). No value is brighter than
/// #FAFAFA except the dark theme's rim, whose white is at a quarter or less.
internal sealed record DewLook(Color Tint, Color Field, Color Edge, Color RimTop, Color RimMid, Color RimBottom, DewShadow[] Active, DewShadow[] Idle, DewShadow[] Capsule, DewShadow[] Menu)
{
    /// Where the rim's middle stop sits down the piece (0 top, 1 bottom).
    public const float RimMidAt = 0.35f;

    /// How wide the rim and the outer line are at `scale`, in physical pixels: whole ones, never less than one.
    public static float LineWidth(float scale) => MathF.Max(1, MathF.Round(scale));

    /// The shadow slots every piece has (the most any kind uses); a kind with fewer leaves the rest empty.
    public const int ShadowSlots = 2;

    private static readonly Color DarkShade = Color.FromRgb(6, 4, 20), LightShade = Color.FromRgb(40, 24, 60);

    public static readonly DewLook Dark = new(
        Tint: Color.FromArgb(184, 32, 32, 37), // .72
        Field: Color.FromArgb(32, 255, 255, 255), // .125
        Edge: Color.FromArgb(140, 4, 4, 8), // .55
        RimTop: Color.FromArgb(61, 255, 255, 255), // .24
        RimMid: Color.FromArgb(18, 255, 255, 255), // .07
        RimBottom: Color.FromArgb(10, 255, 255, 255), // .04
        Active: [new(DarkShade, 0.50f, 28, 70), new(DarkShade, 0.30f, 2, 8)],
        Idle: [new(DarkShade, 0.30f, 14, 34)],
        Capsule: [new(DarkShade, 0.28f, 6, 18)],
        Menu: [new(DarkShade, 0.50f, 18, 44), new(DarkShade, 0.30f, 2, 8)]);

    public static readonly DewLook Light = new(
        Tint: Color.FromArgb(189, 242, 242, 246), // .74
        Field: Color.FromArgb(219, 250, 250, 250), // .86
        Edge: Color.FromArgb(33, 17, 17, 17), // .13
        RimTop: Color.FromArgb(240, 248, 248, 248), // .94
        RimMid: Color.FromArgb(128, 248, 248, 248), // .50
        RimBottom: Color.FromArgb(77, 248, 248, 248), // .30
        Active: [new(LightShade, 0.22f, 28, 70), new(LightShade, 0.12f, 2, 8)],
        Idle: [new(LightShade, 0.12f, 14, 34)],
        Capsule: [new(LightShade, 0.10f, 6, 18)],
        Menu: [new(LightShade, 0.22f, 18, 44), new(LightShade, 0.12f, 2, 8)]);

    public static DewLook For(bool dark) => dark ? Dark : Light;

    /// The shadows of a piece: the capsule's, or a window's as it is in use or not.
    public DewShadow[] Shadows(bool capsule, bool active) => capsule ? Capsule : active ? Active : Idle;

    /// The shadow in slot `i` of `kind`; an empty one past its end.
    public static DewShadow Slot(DewShadow[] kind, int i) => i < kind.Length ? kind[i] : default;
}
