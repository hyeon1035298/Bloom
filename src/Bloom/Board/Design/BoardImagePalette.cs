using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Board.Design;

/// An image card's colour strip: the palette Bloom makes of any picture (PaletteExtract, the palette view's own), as
/// #RRGGBB codes, so a board picture and a Lens area of the same pixels give the same colours.
internal static class BoardImagePalette
{
    /// The picture file's PaletteExtract.DefaultCount main colours, largest share first; none when it doesn't read.
    public static List<string> Of(string? picturePath) =>
        Bloom.App.Host.ReadPoints(picturePath) is { } points
            ? PaletteExtract.Of(points).Select(c => $"#{c.Color.R:X2}{c.Color.G:X2}{c.Color.B:X2}").ToList()
            : [];
}
