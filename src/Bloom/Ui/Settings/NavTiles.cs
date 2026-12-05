using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's settings sidebar: each category's icon on a small coloured square, a top-to-bottom gradient of one hue
/// (the approved frame's colours), so the list is found by colour as well as by name. The same in both themes; the
/// glyph on it is off-white. A category without a colour of its own (a newer one) takes the neutral gray.
internal static class NavTiles
{
    /// The tile's side and corner, and its glyph's size.
    public const double Size = 20, Radius = 6, GlyphSize = 11;

    private static readonly (uint top, uint bottom) Gray = (0xA1A1AA, 0x71717A);

    private static readonly Dictionary<string, (uint top, uint bottom)> Colours = new()
    {
        ["general"] = Gray,
        ["launcher"] = (0x5B9BFF, 0x2F6FE6),
        ["features"] = (0xFFB547, 0xF08A12),
        ["shortcuts"] = (0x8B97A8, 0x5B6577),
        ["ai"] = (0xB18CFF, 0x8452EC),
        ["accounts"] = (0x3FD3C0, 0x13A594),
        ["mcp"] = (0x5AD77E, 0x22A84C),
        ["notices"] = (0xFF7B72, 0xE5484D),
        ["tools"] = (0xF5CF4A, 0xD9A20B),
        ["addons"] = (0x8D8FFF, 0x5B5FF0),
        ["data"] = (0x4CC3FF, 0x1593D6),
        ["about"] = Gray,
    };

    private static readonly Dictionary<string, LinearGradientBrush> brushes = new();

    /// Whether the category has a colour of its own.
    public static bool Has(string key) => Colours.ContainsKey(key);

    /// The tile's fill for a category (one frozen brush per category).
    public static Brush Fill(string key)
    {
        if (brushes.TryGetValue(key, out var hit)) return hit;
        var (top, bottom) = Colours.GetValueOrDefault(key, Gray);
        var b = new LinearGradientBrush(Rgb(top), Rgb(bottom), new Point(0, 0), new Point(0, 1));
        b.Freeze();
        brushes[key] = b;
        return b;
    }

    private static Color Rgb(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
}
