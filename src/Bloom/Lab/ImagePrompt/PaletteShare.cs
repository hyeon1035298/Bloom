namespace Bloom.Lab;

/// A colour of the reference as "#RRGGBB" and its share of the picture (0–1).
internal sealed record PaletteShare(string Hex, double Share);
