using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The colour view's Ctrl+K copies past HEX, RGB and HSL: CSS Color 4's oklch() and its space-separated rgb().
internal static class ColorFormatActions
{
    public static ActionItem Oklch(Color c) => new() { Title = Tr("OKLCH 복사", "Copy OKLCH"), Glyph = G.Copy, Run = () => Launch.Copy(ColorCodes.Oklch(c)) };

    public static ActionItem RgbModern(Color c) => new() { Title = Tr("RGB 복사 (쉼표 없이)", "Copy RGB (no commas)"), Glyph = G.Copy, Run = () => Launch.Copy(ColorCodes.RgbModern(c)) };

    /// The toast after one colour code is copied, the code as copied.
    public static string Copied(string code) => Tr($"{code} 복사 완료", $"Copied {code}");
}
