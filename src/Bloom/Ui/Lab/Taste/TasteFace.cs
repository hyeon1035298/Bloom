using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// Words set in a font of the taste: the face by its name, Bloom's own behind it for one this PC does not have.
internal static class TasteFace
{
    private const string Behind = ", Segoe UI, Malgun Gothic";

    /// Whether this PC has the face, so what is set in it is really it.
    public static bool Here(string family)
    {
        try
        {
            return new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var face)
                && (face.FamilyNames.Values.Contains(family, StringComparer.OrdinalIgnoreCase) || face.Win32FamilyNames.Values.Contains(family, StringComparer.OrdinalIgnoreCase));
        }
        catch (ArgumentException)
        {
            return false; // no name a font can have
        }
    }

    public static TextBlock Words(string text, string family, int weight, double size, Brush ink)
    {
        var t = Theme.T(text, size, ink, FontWeight.FromOpenTypeWeight(Math.Clamp(weight, 1, 999)));
        t.FontFamily = new FontFamily(family + Behind);
        return t;
    }

    /// The tile before a font's row: an A in its heaviest weight.
    public static FrameworkElement Mark(TasteFont font)
    {
        var letter = Words("A", font.Family, font.Weights.Count > 0 ? font.Weights[^1] : 400, 15, Theme.P.Text);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        letter.VerticalAlignment = VerticalAlignment.Center;
        return new SmoothBorder { Width = StudioRow.Lead, Height = StudioRow.Lead, Role = () => StudioRow.LeadCorner, Background = Theme.P.Tile, Child = letter };
    }
}
