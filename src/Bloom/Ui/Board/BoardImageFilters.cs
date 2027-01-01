using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The ways a picture card can be looked at: in order, in a word (`Name`) and in full (`Tip`).
internal static class BoardImageFilters
{
    public static IReadOnlyList<(ImageFilter Filter, string Name, string Tip)> All() =>
    [
        (ImageFilter.Normal, Tr("원본", "Original"), Tr("원본", "Original")),
        (ImageFilter.ValueL, Tr("명도", "Value"), Tr("명도(L*)", "Value (L*)")),
        (ImageFilter.FlipH, Tr("좌우 반전", "Flip H"), Tr("좌우 반전", "Flip horizontal")),
        (ImageFilter.FlipV, Tr("상하 반전", "Flip V"), Tr("상하 반전", "Flip vertical")),
        (ImageFilter.Protan, Tr("적색약", "Protan"), Tr("적록(Protan)", "Red-green (Protan)")),
        (ImageFilter.Deutan, Tr("녹색약", "Deutan"), Tr("녹적(Deutan)", "Green-red (Deutan)")),
        (ImageFilter.Tritan, Tr("청색약", "Tritan"), Tr("청황(Tritan)", "Blue-yellow (Tritan)")),
    ];

    /// The filter in a word.
    public static string NameOf(ImageFilter filter)
    {
        foreach (var (each, name, _) in All())
            if (each == filter) return name;
        return "";
    }

    /// `picture` as the filter shows it, filling what is painted with it.
    public static ImageBrush Brush(BitmapSource picture, ImageFilter filter)
    {
        var brush = new ImageBrush(BoardCardPainter.Through(picture, filter)) { Stretch = Stretch.UniformToFill };
        if (filter is ImageFilter.FlipH or ImageFilter.FlipV)
            brush.RelativeTransform = new ScaleTransform(filter == ImageFilter.FlipH ? -1 : 1, filter == ImageFilter.FlipV ? -1 : 1, 0.5, 0.5);
        brush.Freeze();
        return brush;
    }
}
