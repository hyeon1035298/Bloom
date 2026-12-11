using System.Windows.Media;

namespace Bloom.Core;

/// A colour typed as a word (ColorWords): the colour and the word as the result names it ("남색", "coral", "blue-500").
internal readonly record struct ColorWord(Color Color, string Label);
