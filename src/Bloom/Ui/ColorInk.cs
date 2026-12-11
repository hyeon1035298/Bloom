using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The words Bloom writes over a colour of the user's (a palette swatch, the colour view's stage, the screen picker's
/// card): off-black or off-white, never pure, whichever stands out more on that colour.
internal static class ColorInk
{
    /// The off-black: the HEX under the palette picture's swatches and the dark words on a light colour.
    public static readonly SolidColorBrush Dark = Frozen(Color.FromRgb(0x20, 0x1A, 0x1C));

    public static SolidColorBrush Light => Palette.OffWhiteBrush;

    /// The ink of the two that reads better on `c` (the contrast with pure black against that with pure white, as the
    /// palette's shares have always been chosen).
    public static SolidColorBrush On(Color c) => ColorBook.Contrast(c, Colors.Black) >= ColorBook.Contrast(c, Colors.White) ? Dark : Light;

    public static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// `ink` at `alpha` (0–255): a tag's fill under words in that ink.
    public static SolidColorBrush Faded(SolidColorBrush ink, byte alpha) => Frozen(Color.FromArgb(alpha, ink.Color.R, ink.Color.G, ink.Color.B));
}
