using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// What a hosted card body is drawn as when it is not live (zoomed out, off the view, dragged, resized, exported). The
/// content's owner supplies it; BoardUiLayer keeps the last picture per card until the owner says it changed.
internal interface IBoardUiPicture
{
    /// The body laid out at `size` (board units) and drawn at `scale` pixels per board unit, its Width and Height in board
    /// units (an image made at 96 × `scale` DPI); null when there is nothing to draw, which leaves the painter's body.
    ImageSource? Render(Size size, double scale);
}
