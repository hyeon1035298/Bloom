using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Board.Design;

/// Glyph coverage counts for one representative character set.
internal readonly record struct ScriptCoverage(int Supported, int Total)
{
    public bool Complete => Total > 0 && Supported == Total;

    public bool Any => Supported > 0;
}

/// Representative script glyph coverage across Korean, Japanese, English and digits.
internal readonly record struct GlyphCoverage(
    ScriptCoverage Korean,
    ScriptCoverage Japanese,
    ScriptCoverage English,
    ScriptCoverage Digits)
{
    public bool HasKorean => Korean.Complete;

    public bool HasJapanese => Japanese.Complete;

    public bool HasEnglish => English.Complete;

    public bool HasDigits => Digits.Complete;
}

/// Family, face, weight, style and glyph coverage metadata for a system or external font file.
internal sealed record FontMetadata(
    string FamilyName,
    string FaceName,
    int Weight,
    string Style,
    bool IsExternalFile,
    string? FilePath,
    GlyphCoverage Coverage);

/// Enumerates installed system font families, loads uninstalled .ttf/.otf files via GlyphTypeface,
/// reads font metadata and detects missing glyphs across Korean, Japanese, English and digit sets.
internal static class TypoInspect
{
    public const string KoreanSample = "가나다한글";
    public const string JapaneseSample = "あいうアイウ";
    public const string EnglishSample = "AaBbZz";
    public const string DigitSample = "0123456789";

    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");

    /// Returns installed system font family names sorted alphabetically (case-insensitive).
    public static IReadOnlyList<string> ListSystemFontFamilies()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var family in Fonts.SystemFontFamilies)
        {
            string name = family.Source;
            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name)) names.Add(name);
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// Reads metadata and glyph coverage for an installed system font family (preferring Regular 400 Normal).
    public static FontMetadata? InspectSystemFont(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName)) return null;

        FontFamily? match = null;
        foreach (var family in Fonts.SystemFontFamilies)
        {
            if (string.Equals(family.Source, familyName, StringComparison.OrdinalIgnoreCase))
            {
                match = family;
                break;
            }
        }
        if (match is null) return null;

        var glyph = PickBestGlyphTypeface(match);
        if (glyph is null) return null;

        return BuildMetadata(glyph, fallbackFamily: match.Source, isExternal: false, filePath: null);
    }

    /// Loads an uninstalled .ttf or .otf font file directly via GlyphTypeface without installing it on the system.
    public static FontMetadata? InspectFontFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return null;
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (PathTooLongException)
        {
            return null;
        }

        if (!File.Exists(fullPath)) return null;

        try
        {
            var glyph = new GlyphTypeface(new Uri(fullPath, UriKind.Absolute));
            return BuildMetadata(glyph, fallbackFamily: Path.GetFileNameWithoutExtension(fullPath), isExternal: true, filePath: fullPath);
        }
        catch (IOException)
        {
            return null;
        }
        catch (FileFormatException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (UriFormatException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// Checks representative Korean, Japanese, English and digit glyph coverage on `glyphTypeface`.
    public static GlyphCoverage CheckCoverage(GlyphTypeface glyphTypeface)
    {
        ArgumentNullException.ThrowIfNull(glyphTypeface);
        var map = glyphTypeface.CharacterToGlyphMap;
        return new GlyphCoverage(
            Korean: CountCoverage(map, KoreanSample),
            Japanese: CountCoverage(map, JapaneseSample),
            English: CountCoverage(map, EnglishSample),
            Digits: CountCoverage(map, DigitSample));
    }

    /// Counts how many Unicode scalar values in `text` resolve to a non-.notdef glyph.
    public static ScriptCoverage CheckTextCoverage(GlyphTypeface glyphTypeface, string text)
    {
        ArgumentNullException.ThrowIfNull(glyphTypeface);
        ArgumentNullException.ThrowIfNull(text);
        return CountCoverage(glyphTypeface.CharacterToGlyphMap, text);
    }

    /// Returns distinct non-whitespace Unicode scalar values in `text` missing from `glyphTypeface` (rendered as □).
    public static IReadOnlyList<Rune> MissingCharacters(GlyphTypeface glyphTypeface, string text)
    {
        ArgumentNullException.ThrowIfNull(glyphTypeface);
        ArgumentNullException.ThrowIfNull(text);
        var map = glyphTypeface.CharacterToGlyphMap;
        var seen = new HashSet<Rune>();
        var missing = new List<Rune>();
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune)) continue;
            if ((!map.TryGetValue(rune.Value, out ushort glyph) || glyph == 0) && seen.Add(rune)) missing.Add(rune);
        }
        return missing;
    }

    private static GlyphTypeface? PickBestGlyphTypeface(FontFamily family)
    {
        GlyphTypeface? best = null;
        int bestScore = int.MaxValue;
        foreach (var typeface in family.GetTypefaces())
        {
            if (!typeface.TryGetGlyphTypeface(out var glyph) || glyph is null) continue;
            int weightPenalty = Math.Abs(typeface.Weight.ToOpenTypeWeight() - FontWeights.Normal.ToOpenTypeWeight());
            int stylePenalty = typeface.Style == FontStyles.Normal ? 0 : 500;
            int stretchPenalty = typeface.Stretch == FontStretches.Normal ? 0 : 200;
            int score = weightPenalty + stylePenalty + stretchPenalty;
            if (score < bestScore)
            {
                bestScore = score;
                best = glyph;
                if (score == 0) break;
            }
        }
        return best;
    }

    private static FontMetadata BuildMetadata(GlyphTypeface glyph, string fallbackFamily, bool isExternal, string? filePath)
    {
        string family = PickLocalizedName(glyph.FamilyNames)
            ?? PickLocalizedName(glyph.Win32FamilyNames)
            ?? fallbackFamily;
        string face = PickLocalizedName(glyph.FaceNames)
            ?? PickLocalizedName(glyph.Win32FaceNames)
            ?? "Regular";
        int weight = glyph.Weight.ToOpenTypeWeight();
        string style = glyph.Style.ToString();
        var coverage = CheckCoverage(glyph);
        return new FontMetadata(family, face, weight, style, isExternal, filePath, coverage);
    }

    private static string? PickLocalizedName(IDictionary<CultureInfo, string>? names)
    {
        if (names is null || names.Count == 0) return null;
        if (names.TryGetValue(EnUs, out string? en) && !string.IsNullOrWhiteSpace(en)) return en;
        if (names.TryGetValue(CultureInfo.InvariantCulture, out string? inv) && !string.IsNullOrWhiteSpace(inv)) return inv;
        foreach (var pair in names)
        {
            if (!string.IsNullOrWhiteSpace(pair.Value)) return pair.Value;
        }
        return null;
    }

    private static ScriptCoverage CountCoverage(IDictionary<int, ushort> map, string sample)
    {
        int total = 0;
        int supported = 0;
        foreach (var rune in sample.EnumerateRunes())
        {
            total++;
            if (map.TryGetValue(rune.Value, out ushort glyph) && glyph != 0) supported++;
        }
        return new ScriptCoverage(supported, total);
    }
}
