using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// A card's first two lines. Beside the mark, the name comes first, then the state with its source and time.
/// A long second line wraps between words, keeping the step number of a question in sight.
internal static class CardWords
{
    public const double Indent = ChatStrip.Seat + ChatStrip.Gap;
    private const double WordGap = 12;

    public static TextBlock Title(string text, bool wrap = false, double size = 14, double line = 19)
    {
        var title = Theme.T(wrap ? Hangul.KeepAll(text) : text, size, Theme.P.Text, Theme.Semi, !wrap);
        title.LineHeight = line;
        title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        if (wrap) title.TextWrapping = TextWrapping.Wrap;
        return title;
    }

    public static WrapPanel Words(string state, Brush ink, params string?[] after)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, -WordGap, 0) };
        Add(state, ink);
        foreach (var word in after) Add(word, Theme.P.TextFaint);
        return row;

        void Add(string? word, Brush brush)
        {
            if (string.IsNullOrEmpty(word)) return;
            var text = Theme.T(word, TextSize.Aside, brush);
            text.Margin = new Thickness(0, 0, WordGap, 0);
            text.LineHeight = 18;
            text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            row.Children.Add(text);
        }
    }
}
