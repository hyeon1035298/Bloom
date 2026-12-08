using System.Windows;
using System.Windows.Media;

namespace Bloom.Ocr;

/// Lines of screen text that read as one paragraph, as 제자리 번역 covers them: where they are in the area (physical
/// pixels from its top-left corner), their text joined, their usual line height, and the colours taken from the screen
/// round them (Back) and inside them (Fore).
internal sealed record CoverBlock(Rect Box, string Source, double LineHeight)
{
    public Color Back { get; init; }
    public Color Fore { get; init; }
}
