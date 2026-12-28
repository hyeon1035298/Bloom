using System;
using System.Windows.Media;

namespace Bloom.Ui;

/// Colours laid over one another, worked out where a contrast is needed and not a picture.
internal static class Layered
{
    /// `over` laid on the opaque `under`.
    public static Color Over(Color under, Color over)
    {
        double a = over.A / 255.0;
        byte Of(byte u, byte o) => (byte)Math.Round(u * (1 - a) + o * a);
        return Color.FromRgb(Of(under.R, over.R), Of(under.G, over.G), Of(under.B, over.B));
    }
}
