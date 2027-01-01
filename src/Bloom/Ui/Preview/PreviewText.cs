using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Text of a preview that goes on over lines: Korean words whole, each line the same height.
internal static class PreviewText
{
    /// `lines`: at most this many, the last one ending in … when there is more.
    public static TextBlock Block(string text, double size, Brush ink, double lineHeight, int? lines = null)
    {
        var t = Theme.T(Core.Hangul.KeepAll(text), size, ink, ellipsis: lines is not null);
        t.TextWrapping = TextWrapping.Wrap;
        t.VerticalAlignment = VerticalAlignment.Top;
        t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        t.LineHeight = lineHeight;
        if (lines is { } most) t.MaxHeight = lineHeight * most;
        return t;
    }
}
