using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

internal static class Keys
{
    /// The room before a cap, the first of a combo too (the words before it add the rest of theirs).
    public const double Gap = 4;

    /// The Enter key as a cap's label; drawn as its icon, which reads at a cap's size where the letterlike arrow does not.
    public const string Enter = "↵";

    /// "Ctrl+Shift+Enter" → [Ctrl][Shift][↵] key caps. The + key itself is "Plus".
    public static StackPanel Caps(string combo, KeyTone tone = KeyTone.Plain)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (string part in combo.Split('+'))
        {
            string label = part switch { "Enter" => Enter, "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→", "Backspace" => "⌫", "Plus" => "+", "Tab" => "Tab", _ => part };
            sp.Children.Add(Cap(label, tone));
        }
        return sp;
    }

    public static SmoothBorder Cap(string label, KeyTone tone = KeyTone.Plain)
    {
        var t = label == Enter ? Theme.Glyph(G.Enter, 11, Theme.P.KeyFg) : Theme.Label(label, 11.5, Theme.P.KeyFg);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return new SmoothBorder
        {
            Role = () => Radii.Key,
            Look = b => Paint(b, t, tone),
            Margin = new Thickness(Gap, 0, 0, 0),
            Child = t,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// A flat rounded square, a step apart from what it lies on.
    private static void Paint(SmoothBorder b, TextBlock t, KeyTone tone)
    {
        var p = Theme.P;
        b.Background = tone switch
        {
            KeyTone.OnAccent => p.AccentKey,
            KeyTone.Raised => p.Chip,
            KeyTone.OnTile => p.TileKey,
            _ => p.Key,
        };
        b.Padding = new Thickness(6, 0, 6, 0);
        b.MinWidth = 22;
        b.Height = 20;
        t.Foreground = tone == KeyTone.OnAccent ? p.MainInk : p.KeyFg;
        t.FontWeight = Theme.Regular;
    }
}
