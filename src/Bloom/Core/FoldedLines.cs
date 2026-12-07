using System;
using System.Windows.Controls;

namespace Bloom.Core;

/// Text with line breaks in a one-line field (the launcher's search line and 빠른 AI): each break shows as ↵, so the
/// field stays one line, and turns back into a line break where the words go to an AI (Unfold). A one-line WPF TextBox
/// would keep only the first line of what is pasted into it.
internal static class FoldedLines
{
    public const char Mark = '↵';

    /// "a\r\nb\nc" → "a↵b↵c".
    public static string Fold(string text) => text.ReplaceLineEndings("\n").Replace('\n', Mark);

    /// "a↵b↵c" → "a\nb\nc".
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
