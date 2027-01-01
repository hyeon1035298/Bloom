using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// The glass's look in one theme of a style (StyleForm.Dark, Light): the tint over the blurred screen, the rim just inside
/// the edge and the shadows: a window in use, one not in use, a small notice floating by itself and a menu
/// (a popup holds its shadow inside it, so the room round it stays small). `Frost`: what the blurred screen comes to under
/// the tint. All of it as it is at the usual glass transparency; `See`: how it follows the user's (Window).
/// No opaque colour is brighter than #FAFAFA; the dark theme's whites are thin layers.
internal sealed record GlassLook(Color Tint, GlassStop[] Rim, SoftShadow[] Active, SoftShadow[] Idle, SoftShadow[] Notice, SoftShadow[] Menu, GlassFrost Frost, GlassSee See)
{
    /// How many stops the rim has in every look, so a switch of look only recolours and moves them.
    public const int RimStops = 4;

    /// Where the light on the rim comes from and goes to, in parts of the sheet's width and height: straight down, or aslant.
    public Point RimFrom { get; init; } = new(0, 0);
    public Point RimTo { get; init; } = new(0, 1);

    /// What is pressed on a window's frame, where the style has it as a piece of the glass (FramePiece); null: it is as plain
    /// as any other button.
    public GlassPiece? Piece { get; init; }

    internal bool UniformTint { get; init; }

    // Tint is the least favourable end for text contrast. Its other end is the same
    // thickness, but a little darker in a dark theme and lighter in a light one.
    internal (Color Top, Color Bottom) TintEnds => Piece is null || UniformTint ? (Tint, Tint) : Tint.G < 128
        ? (Tint, Color.FromArgb(Tint.A, 0x0F, 0x10, 0x14))
        : (Color.FromArgb(Tint.A, 0xFA, 0xFA, 0xFA), Tint);

    /// How wide the rim is at `scale`, in physical pixels: whole ones, never less than one.
    public static float LineWidth(float scale) => MathF.Max(1, MathF.Round(scale));

    /// The shadow slots every window has (the most any kind uses); a kind with fewer leaves the rest empty.
    public const int ShadowSlots = 2;

    /// 설정 > 테마 > 창 투명도, percent: the least and the most the user can pick, and the one the looks are written for
    /// (Settings.GlassTransparency's own). Windows blurs the screen behind by a fixed amount: past Frosted the blurred
    /// picture itself gives way to the screen as it is (Haze).
    public const int Least = 15, Usual = 30, Frosted = 75, Most = 100;

    /// How much of the blurred picture is left at Most.
    private const float LeastHaze = 0.2f;

    /// How much of the blurred picture covers the screen behind; through the rest that is seen sharp.
    public float Haze { get; private init; } = 1;

    /// How much of a card's fill is left (Palette.FollowGlass): a card gives way with the tint, so that it stays a card on
    /// the glass and not a solid sheet over it.
    public double CardShare { get; private init; } = 1;

    private static GlassLook? table, seen; // the look last asked for, as its table has it and as it is seen
    private static int seenAt;

    /// The look of the glass, the menus and the floating cards in the style shown, at the transparency the user set; without
    /// transparency effects as it is at the usual one. The same object until one of these changes.
    public static GlassLook Window(bool dark)
    {
        var style = StyleForm.Now;
        var look = dark ? style.Dark : style.Light;
        int see = Theme.Acrylic ? Settings.Current.GlassTransparency : Usual;
        if (seen is null || !ReferenceEquals(look, table) || see != seenAt) (table, seenAt, seen) = (look, see, look.At(see));
        return seen;
    }

    /// Every look there is, for what has to hold them all (ShadowReach).
    public static readonly GlassLook[] All = [.. StyleForm.All.SelectMany(style => new[] { style.Dark, style.Light })];

    /// This look at `see` percent: the tint thins until Frosted, and past it the blur gives way.
    internal GlassLook At(int see)
    {
        see = Math.Clamp(see, Least, Most);
        float past = (Math.Min(see, Frosted) - Usual) / (float)(Frosted - Usual), bare = Math.Max(0, see - Frosted) / (float)(Most - Frosted);
        return this with
        {
            Tint = Tint with { A = (byte)Math.Round(Math.Min(255, Bared(Tint.A * (1 - See.Give * past), bare))) },
            Frost = Frost.Toward(See.Frost, Math.Max(0, past)),
            Haze = HazeAt(bare),
            CardShare = 1 + (See.Card - 1) * Math.Max(0, past),
        };
    }

    private static float HazeAt(float bare) => 1 - (1 - LeastHaze) * bare;

    /// The tint's alpha `bare` of the way from Frosted, where it is `frosted`, to Most, where it is See.Bare of that. A tint
    /// that has to thicken does so no sooner than the words need it: what comes through of the window that is hardest on
    /// them is then as bright all along as it is at Most.
    private double Bared(double frosted, float bare)
    {
        if (bare <= 0 || See.Bare <= 1) return frosted * (1 + (See.Bare - 1) * bare * bare);
        double own = Tint.G / 255.0, last = Hardest(1), now = Hardest(bare);
        double held = last + (own - last) * frosted * See.Bare / 255;
        return Math.Max(frosted, 255 * (now - held) / (now - own));
    }

    /// The grey a white window behind the dark theme's glass comes to under the tint, a black one behind the light theme's.
    private double Hardest(float bare) => Tint.G < 128 ? 1 - HazeAt(bare) * (1 - See.Frost.White) : HazeAt(bare) * See.Frost.Black;

    /// The shadows of a window, in use or not.
    public SoftShadow[] Shadows(bool active) => active ? Active : Idle;

    /// The shadow in slot `i` of `kind`; an empty one past its end.
    public static SoftShadow Slot(SoftShadow[] kind, int i) => i < kind.Length ? kind[i] : default;
}
