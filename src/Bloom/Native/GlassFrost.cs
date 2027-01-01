namespace Bloom.Native;

/// What the frost makes of the screen behind a window (GlassEffect.Make): its colours spread by `Saturation`, and its light
/// brought between `Black`, which a black window comes to, and `White`, which a white one does, along the power `Bend`
/// (under 1 a dim place comes out lighter).
internal readonly record struct GlassFrost(float Black, float White, float Bend, float Saturation)
{
    /// `share` of the way from this one to `other`.
    public GlassFrost Toward(GlassFrost other, float share)
    {
        float Mix(float from, float to) => from + (to - from) * share;
        return new(Mix(Black, other.Black), Mix(White, other.White), Mix(Bend, other.Bend), Mix(Saturation, other.Saturation));
    }
}
