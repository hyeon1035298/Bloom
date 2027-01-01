using System.Windows.Media;

namespace Bloom.Ui;

/// A piece of clear glass that floats on a window's frame, in one theme (FramePiece): its fill at its upper edge and at its
/// foot, the same under the pointer, the line just inside its edge, the light along its upper one and its shadow.
internal sealed record GlassPiece(Color Top, Color Foot, Color TopOver, Color FootOver, Color Rim, Color Light, SoftShadow[] Shadow);
