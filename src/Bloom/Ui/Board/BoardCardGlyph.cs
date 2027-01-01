using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The icon that stands for a kind of card, the same one on the card, in the outline and in the work card. An AI task
/// has Bloom's sparkle, which is drawn and not an icon of the font.
internal static class BoardCardGlyph
{
    private const char Letters = '\uE8D2', Note = '\uE70B', Sides = '\uE8AB';

    public static char Of(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Image => G.Camera,
        BoardItemKind.ColorToken => G.Palette,
        BoardItemKind.Compare => Sides,
        BoardItemKind.Typo => Letters,
        BoardItemKind.FilePin => G.Attach,
        BoardItemKind.Sticky => Note,
        BoardItemKind.Ui => G.Sliders,
        _ => G.Document,
    };
}
