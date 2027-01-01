using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Text on a card of a preview, wherever it comes from (a clip, a file, a note, a question): from the top left, a few words
/// larger than what is read, code in its own face.
internal static class TextCard
{
    /// Up to this many characters in one line stand large.
    private const int FewWords = 48;

    private const double LargeLine = 32, ReadSize = 15, ReadLine = 24, CodeLine = 20;

    /// From the card's edge to the text.
    public static Thickness Pad => new(18, 15, 18, 15);

    /// `code`: known to be code, whatever is in it.
    public static bool IsCode(string text, bool code) => code || LooksLikeCode(text);

    public static Brush Ground(bool code) => code ? Theme.P.Code : NoteCard.Plane;

    /// The text itself, for a card or a scroller in one.
    public static TextBlock Words(string text, bool code)
    {
        if (code)
        {
            var lines = PreviewText.Block(text, TextSize.Note, Theme.P.Text, CodeLine);
            lines.FontFamily = Theme.Mono;
            return lines;
        }
        bool few = text.Length <= FewWords && !text.Contains('\n');
        return PreviewText.Block(text, few ? TextSize.Name : ReadSize, Theme.P.Text, few ? LargeLine : ReadLine);
    }

    public static SmoothBorder Of(string text, bool code)
    {
        code = IsCode(text, code);
        return new SmoothBorder { Child = Words(text, code), Role = () => Radii.Raised, Background = Ground(code), Padding = Pad };
    }

    private static bool LooksLikeCode(string s)
    {
        int braces = 0;
        foreach (char c in s.Length > 2000 ? s[..2000] : s)
            if (c is '{' or '}' or ';' or '<' or '>' or '=') braces++;
        return braces > 12;
    }
}
