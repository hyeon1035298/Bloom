using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

internal static class Keys
{
    /// "Ctrl+Shift+Enter" → [Ctrl][Shift][↵] key caps.
    public static StackPanel Caps(string combo)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (string part in combo.Split('+'))
        {
            string label = part switch { "Enter" => "↵", "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→", "Backspace" => "⌫", "Tab" => "Tab", _ => part };
            sp.Children.Add(Cap(label));
        }
        return sp;
    }

    public static SmoothBorder Cap(string label)
    {
        var t = Theme.Label(label, 11, Theme.P.KeyFg, Theme.Medium);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        if (label is "↵" or "↑" or "↓" or "←" or "→" or "⌫") t.FontSize = 12;
        return new SmoothBorder
        {
            Role = () => Radii.Control(4, 20),
            Look = b => Paint(b, t),
            Padding = new Thickness(6, 0, 6, 0),
            MinWidth = 20,
            Height = 20,
            Margin = new Thickness(3, 0, 0, 0),
            Child = t,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// The default style's cap has a shade along its lower edge (a key you press); 이슬's is a flat faint capsule with
    /// the words in the text colour.
    private static void Paint(SmoothBorder b, TextBlock t)
    {
        bool dew = UiStyle.Dew;
        b.Background = dew ? Theme.P.Dew.Kbd : Theme.P.Key;
        b.BottomLine = dew ? null : Theme.P.Shade;
        t.Foreground = dew ? Theme.P.Text : Theme.P.KeyFg;
    }
}
