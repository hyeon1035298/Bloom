namespace Bloom.Ui;

/// One piece of a 이슬 glass window, in the window's physical pixels: a rounded rectangle of glass with its own rim,
/// outer line and shadow. A window is one piece; the launcher is two (the search capsule and the results panel).
/// `Capsule`: a piece floating alone above another (the search capsule), with the shorter capsule shadow and the
/// raised field over its glass.
internal readonly record struct GlassPiece(float X, float Y, float Width, float Height, float Radius, bool Capsule = false);
