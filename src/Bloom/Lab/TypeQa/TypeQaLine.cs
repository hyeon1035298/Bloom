using System.Collections.Generic;

namespace Bloom.Lab;

/// A text line of a glyph image (1-based), its slope (image y per x, 0 = level) and its alignment lines keyed by
/// type-qa's family names (기준선, x높이, 대문자선 for Latin; the jamo edge families for Hangul).
internal sealed record TypeQaLine(int Line, double Slope, IReadOnlyDictionary<string, TypeQaFamily> Families)
{
    /// The family's height at image x, or null when it has no line.
    public double? Y(string family, double x) =>
        Families.TryGetValue(family, out var f) && f.Intercept is { } c ? c + Slope * x : null;
}
