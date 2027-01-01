using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// An item's icon with no tile under it: a sign in the words' colour, an AI's mark in its own, a program's picture as
/// it is.
internal static class BareIcon
{
    /// `sign`: how large a sign or a mark is; `picture`: a program's or a file's own.
    private static FrameworkElement Of(IconSpec spec, double sign, double picture, Brush ink)
    {
        FrameworkElement icon;
        if (spec.Fill is { } fill) icon = new SmoothBorder { Width = picture, Height = picture, CornerRadius = new CornerRadius(5), Background = fill };
        else if (spec.Ai is { } ai) icon = AiMark.Of(ai, sign);
        else if (spec.Mono is { } mono) icon = OffTile(Icons.MonoTile(mono, picture), sign);
        else if (spec.ShellPath is null && spec is { Text: null, Area: null, Fill: null, Glyph: not '\0' })
            icon = spec.Glyph == G.Sparkle ? Theme.Sparkle(sign, ink) : Theme.Glyph(spec.Glyph, sign, ink);
        else icon = Icons.Build(spec, picture);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }

    /// The icon in the middle of a box of `size`, its picture as large as the box.
    public static Border Boxed(IconSpec spec, double size, double sign, Brush? ink = null) =>
        new() { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = Of(spec, sign, size, ink ?? Theme.P.Text) };

    /// The picture or the letters a name icon has on its tile, without the tile.
    private static FrameworkElement OffTile(FrameworkElement tile, double sign)
    {
        if (tile is not Border { Child: FrameworkElement drawn } holder) return tile;
        holder.Child = null;
        switch (drawn)
        {
            case Shape shape:
                shape.Fill = Theme.P.Text;
                shape.Width = shape.Height = sign;
                break;
            case TextBlock words:
                words.Foreground = Theme.P.Text;
                words.FontSize = sign * (words.Text.Length > 1 ? 0.7 : 0.9); // as large as the signs beside it look
                break;
        }
        return drawn;
    }
}
