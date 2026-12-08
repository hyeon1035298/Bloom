using System.Collections.Generic;

namespace Bloom.Ocr.GoogleLens;

/// What Lens made of a picture: the paragraphs in its order, and the language it read the text as ("" when it gave none).
internal sealed record LensReading(IReadOnlyList<LensParagraph> Paragraphs, string Language);
