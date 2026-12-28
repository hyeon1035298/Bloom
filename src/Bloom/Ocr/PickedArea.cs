namespace Bloom.Ocr;

/// A finished pick. The pixels of a covered picture must never be replaced by a fresh screen
/// grab of the same rectangle, even when reading it again in another language.
internal readonly record struct PickedArea(ScreenRect Rect, byte[] Bgra, string? Then, bool Covered);
