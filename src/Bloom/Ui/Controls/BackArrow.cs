using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The way back in the head of a page: ← at one size. ‹ and › are for what folds away at a side and for turning a page.
internal static class BackArrow
{
    public const double Size = 16;

    public static TextBlock Make() => Theme.Glyph(G.Back, Size, Theme.P.TextDim);
}
