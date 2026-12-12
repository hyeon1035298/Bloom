namespace Bloom.Board.A2ui;

/// One surface a batch created, updated or deleted; State is the surface after the batch (null when deleted).
internal sealed record A2uiSurfaceChange(string SurfaceId, A2uiChangeKind Kind, A2uiSurfaceState? State);
