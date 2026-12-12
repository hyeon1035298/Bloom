namespace Bloom.Board.App;

/// Where a new live card goes on the board: its top-left corner in board units, its width, and the frame it sits in
/// (null: none). Its height until the renderer measures it is BoardUiSurfaces.DefaultHeight.
internal sealed record BoardUiSpot(double X, double Y, double W, string? FrameId);
