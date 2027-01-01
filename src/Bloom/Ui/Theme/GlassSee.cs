using Bloom.Native;

namespace Bloom.Ui;

/// How a look of the glass follows the transparency the user set (GlassLook.At). Until GlassLook.Frosted: `Give`, the part of
/// the tint that goes, `Frost`, what the frost comes to, holding back more of what is behind as less tint covers it, and
/// `Card`, what is left of a card's fill, which stays so from there on. Past it: `Bare`, what the tint comes to at the
/// most, as a part of what it was (over a screen nothing blurs or holds back, words may need more of it).
internal sealed record GlassSee(double Give, GlassFrost Frost, double Bare, double Card);
