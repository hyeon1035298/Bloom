namespace Bloom.Lab;

/// One step of the type scale: its role, size in px, weight, line height in px (null when not given) and tracking as written ("-0.02em").
internal sealed record TasteStep(string Role, double Px, int Weight, double? Line, string Tracking);
