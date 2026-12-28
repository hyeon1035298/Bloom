using System.Windows;

namespace Bloom.Ui;

/// What is chosen on the canvas: the place `Area` on `Board` (in the board's own units), the tag over its corner, and
/// whether its frame can be moved and sized by hand.
internal sealed record StudioSelection(StudioBoard Board, Rect Area, string? Tag = null, bool Movable = false);
