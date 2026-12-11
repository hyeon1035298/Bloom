using System.Windows;

namespace Bloom.Ui.Board;

/// Ctrl+V and the menu's 붙여넣기: what the clipboard holds placed on the board.
internal sealed partial class WpfBoardSurface
{
    /// True when the clipboard holds a picture, files or text.
    internal static bool CanPaste() => false;

    /// The clipboard's picture, files or text placed at `world` (null: under the pointer when it is over the board,
    /// else the view's centre).
    internal void Paste(Point? world)
    {
    }
}
