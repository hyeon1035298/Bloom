using System.Globalization;
using System.Text;

namespace Bloom.Board.A2ui;

/// The protocol's identifier rule (Unicode UAX #31 default identifiers) for function names, argument names and
/// metadata keys: a start character (letter, letter number or '_') followed by continue characters (those plus marks,
/// digits and connector punctuation).
internal static class A2uiNames
{
    public static bool IsIdentifier(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        bool first = true;
        foreach (var rune in name.EnumerateRunes())
        {
            if (first ? !IsStart(rune) : !IsContinue(rune)) return false;
            first = false;
        }
        return true;
    }

    public static bool IsStart(Rune rune)
    {
        // '_' and Unicode's Other_ID_Start, which the general categories below miss
        if (rune.Value is '_' or 0x1885 or 0x1886 or 0x2118 or 0x212E or 0x309B or 0x309C) return true;
        switch (Rune.GetUnicodeCategory(rune))
        {
            case UnicodeCategory.UppercaseLetter:
            case UnicodeCategory.LowercaseLetter:
            case UnicodeCategory.TitlecaseLetter:
            case UnicodeCategory.ModifierLetter:
            case UnicodeCategory.OtherLetter:
            case UnicodeCategory.LetterNumber:
                return true;
            default:
                return false;
        }
    }

    public static bool IsContinue(Rune rune)
    {
        if (IsStart(rune)) return true;
        // Unicode's Other_ID_Continue (middle dots, Ethiopic digits, Tai Tham digit one) and ZWNJ/ZWJ
        if (rune.Value is 0x00B7 or 0x0387 or (>= 0x1369 and <= 0x1371) or 0x19DA or 0x200C or 0x200D or 0x30FB or 0xFF65) return true;
        switch (Rune.GetUnicodeCategory(rune))
        {
            case UnicodeCategory.NonSpacingMark:
            case UnicodeCategory.SpacingCombiningMark:
            case UnicodeCategory.DecimalDigitNumber:
            case UnicodeCategory.ConnectorPunctuation:
                return true;
            default:
                return false;
        }
    }

    /// Whether the character at `index` continues an identifier (a surrogate pair is read as one character).
    public static bool IsContinueAt(string text, int index)
    {
        if (index >= text.Length) return false;
        return Rune.TryGetRuneAt(text, index, out var rune) ? IsContinue(rune) : false;
    }
}
