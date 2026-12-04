using System;
using System.Buffers;

namespace Bloom.Core;

/// Cheap looks that tell a parser of typed lines (the calculator, the date and world-clock cards, timers) that its
/// patterns can't match, before it runs them on each keystroke. Each errs towards "may match": a line it lets through
/// is read exactly as before.
internal static class QuickReject
{
    /// A digit as a pattern's \d takes it: any Unicode decimal digit, not only 0–9 (full-width ones too).
    public static bool HasDigit(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
            if (char.IsDigit(c))
                return true;
        return false;
    }

    /// Letters a case-blind pattern may take as plain ones (ſ as s, the Kelvin sign as k …): a line with any falls
    /// through to the patterns, as a word list can't vouch for it.
    public static bool HasFoldingLetters(ReadOnlySpan<char> s) => s.ContainsAnyInRange('\u0100', '\u2BFF');

    /// Any of the words in `s`, ignoring case (or a letter the words can't vouch for).
    public static bool HasAny(ReadOnlySpan<char> s, SearchValues<string> words) => s.ContainsAny(words) || HasFoldingLetters(s);
}
