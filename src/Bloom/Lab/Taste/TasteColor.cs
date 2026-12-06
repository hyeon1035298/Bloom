namespace Bloom.Lab;

/// A colour of the taste: `#rrggbb` (lower case), its role (ink, ground, accent) and where it appears.
internal sealed record TasteColor(string Hex, string Role, string Use);
