using System.Windows.Media;

namespace Bloom.Ui;

/// One soft shadow under a glass window, a card or a drop, in dip at 100 %, in CSS box-shadow's terms: a colour at an
/// opacity, moved down by `OffsetY`, blurred by `Blur` (GlassSheet turns it into composition's blur radius) and grown by
/// `Spread` before it (below 0: smaller than what casts it, so it shows under it and not beside it). An opacity of 0 is
/// no shadow (a slot the kind leaves empty).
internal readonly record struct SoftShadow(Color Color, float Opacity, float OffsetY, float Blur, float Spread = 0);
