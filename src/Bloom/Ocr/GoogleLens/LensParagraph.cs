using System.Collections.Generic;

namespace Bloom.Ocr.GoogleLens;

/// One paragraph Lens read: its lines' text and places, and its translation when Lens made one (null when it did not:
/// already in the target language, or a pair it does not translate). Colours are ARGB as Lens sends them (0 = none),
/// taken from the translation's first line.
internal sealed record LensParagraph(IReadOnlyList<string> Lines, IReadOnlyList<LensBox> Boxes, string? Translation, uint TextColor, uint BackColor);
