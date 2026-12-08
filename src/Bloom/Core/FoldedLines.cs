using System;
using System.Windows.Controls;

namespace Bloom.Core;

/// Text with line breaks in a one-line field (the launcher's search line and 빠른 AI): each break shows as a space, so
/// the field stays one line and the search reads the lines as words, and turns back into a line break where the words go
/// to an AI (Unfold), which shows them on their lines. A one-line WPF TextBox would keep only the first line of a paste.
internal static class FoldedLines
{
    /// FOUR-PER-EM SPACE: as wide as a space and a space to the search's word split, but not one a person types, so it
    /// can stand for a line break.
    public const char Mark = ' ';

    /// "a\r\nb\nc" → "a b c" (the spaces being Mark).
    public static string Fold(string text) => text.ReplaceLineEndings("\n").Replace('\n', Mark);

    /// Every Mark back to "\n".
    public static string Unfold(string text) => text.Replace(Mark, '\n');

    /// A paste with line breaks into the one-line `box`: the whole text, folded, in place of the selection (breaks at
    /// its ends dropped: a copied line often ends in one), the caret after it. False when the text has no line break,
    /// for the box to paste it the usual way.
    public static bool Paste(TextBox box, string text)
    {
        if (text.IndexOfAny(['\r', '\n']) < 0) return false;
        string folded = Fold(text.Trim('\r', '\n'));
        int at = box.SelectionStart;
        box.SelectedText = folded;
        box.Select(at + folded.Length, 0);
        return true;
    }
}
