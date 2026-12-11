using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The colour view's Ctrl+K copies past HEX, RGB and HSL: CSS Color 4's oklch() and its space-separated rgb(), and the
/// nearest Tailwind name.
internal static class ColorFormatActions
{
    public static ActionItem Oklch(Color c) => new() { Title = Tr("OKLCH 복사", "Copy OKLCH"), Glyph = G.Copy, Run = () => Launch.Copy(ColorCodes.Oklch(c)) };

    public static ActionItem RgbModern(Color c) => new() { Title = Tr("RGB 복사 (쉼표 없이)", "Copy RGB (no commas)"), Glyph = G.Copy, Run = () => Launch.Copy(ColorCodes.RgbModern(c)) };

    /// Tailwind 이름 복사: the name of the Tailwind colour nearest `c` in its title, with ≈ before it when that colour
    /// looks different (TailwindColors.Close); Enter copies the name alone. Null when the list did not read.
    public static ActionItem? TailwindName(Color c)
    {
        if (TailwindColors.Nearest(c) is not { } near) return null;
        var (name, distance) = near;
        string shown = distance <= TailwindColors.Close ? name : Approximate + name;
        return new() { Title = Tr($"Tailwind 이름 복사 {shown}", $"Copy Tailwind name {shown}"), Glyph = G.Copy, Run = () => Launch.Copy(name) };
    }

    /// The mark before a Tailwind name that is only the nearest, not the colour itself.
    public const string Approximate = "≈";

    /// The toast after one colour code is copied, the code as copied.
    public static string Copied(string code) => Tr($"{code} 복사 완료", $"Copied {code}");

    /// The toast after a list of `count` HEX codes is copied (a palette's, the colours of one pick).
    public static string CopiedHexes(int count) => Tr($"HEX {count}개 복사 완료", $"Copied {count} HEX codes");
}
