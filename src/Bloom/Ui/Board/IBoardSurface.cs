using System.Windows;

namespace Bloom.Ui.Board;

/// What BoardWindow and its panels need of the board view: its pan and zoom, a redraw, and the moves that bring a part of
/// the board into sight.
internal interface IBoardSurface
{
    BoardViewport Viewport { get; }

    /// The part of the board the view shows, in board (world) coordinates.
    Rect VisibleWorldBounds { get; }

    /// Draws the board again on the next frame (after a change the view was not told of).
    void Invalidate();

    /// Every card and frame in sight.
    void FitToContent();

    /// Moves smoothly to a card (or a frame or a pin comment with that id) and selects it.
    void FocusItem(string itemId);

    Point ScreenToWorld(Point screen);

    Point WorldToScreen(Point world);
}
