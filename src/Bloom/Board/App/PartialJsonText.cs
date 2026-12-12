namespace Bloom.Board.App;

/// A string field read from JSON that may still be coming: its value so far (escapes decoded) and whether its closing
/// quote came.
internal sealed record PartialJsonText(string Value, bool Closed);
