using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;

namespace Bloom.App;

/// What is made of a text read from the screen, for its card and its view.
internal static class OcrText
{
    /// Longer than any card is wide: the card cuts it again at its own edge.
    internal const int LongestLine = 80;

    /// The first `count` lines that have words, each cut.
    public static IReadOnlyList<string> FirstLines(string text, int count = 2) =>
        text.Split('\n').Select(l => AgentText.Line(l, LongestLine)).OfType<string>().Take(count).ToList();

    /// The whole text on one line.
    public static string OneLine(string text) => string.Join(" ", text.Split('\n'));
}
