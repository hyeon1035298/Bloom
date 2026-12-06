namespace Bloom.Lab;

/// One alignment line type-qa set for a text line: how it was set (its own wording), where it crosses x = 0 (null when no
/// line was set) and how many flat glyph ends it rests on. Its height at x is Intercept + slope × x (TypeQaLine).
internal sealed record TypeQaFamily(string Method, double? Intercept, int FlatEdges);
