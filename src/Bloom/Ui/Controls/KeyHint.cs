using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A key and what it does, as a window's footer says it: the caps, then the words.
internal static class KeyHint
{
    /// From one hint to the next.
    public const double Between = 20;

    private const double WordGap = 8;

    public static StackPanel Make(string words, string keys)
    {
        var caps = Keys.Caps(keys, KeyTone.Raised);
        caps.Margin = new Thickness(-Keys.Gap, 0, 0, 0);
        var said = Theme.T(words, TextSize.Note, Theme.P.TextDim, ellipsis: false);
        said.Margin = new Thickness(WordGap, 0, 0, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { caps, said } };
    }
}
