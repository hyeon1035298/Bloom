namespace Bloom.Lab;

/// One piece of a taste canvas: its template id, its name as the canvas labels it, and the gate's picture of it alone.
internal sealed record TastePiece(string Id, string Name, string Shot);
