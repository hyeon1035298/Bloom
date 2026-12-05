using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// 이슬's selected row is filled with the accent (DewInk.Sel), so what is written on it turns OffWhite: every word and
/// glyph, a mark drawn in the accent, the key caps, which sink into the fill (DewInk.KeySel), and an icon's tile, a
/// light one in either theme (DewInk.TileSel). Each element's own colours are kept while it is lit and given back when
/// the row is let go; pictures (app icons) stay as they are.
internal static class SelectedInk
{
    private sealed class Kept
    {
        public Brush? Brush;
        public Brush? Bottom;
    }

    private static readonly ConditionalWeakTable<DependencyObject, Kept> Lit = new();

    /// Lights (`on`) or lets go of what is under `root`.
    public static void Set(DependencyObject root, bool on)
    {
        if (on) Light(root);
        else Restore(root);
    }

    private static void Light(DependencyObject el)
    {
        var p = Theme.P;
        switch (el)
        {
            case TextBlock t when !Lit.TryGetValue(t, out _):
                Lit.Add(t, new Kept { Brush = t.Foreground });
                t.Foreground = Palette.OffWhiteBrush;
                return; // its inlines take its colour
            case Shape s when (ReferenceEquals(s.Fill, p.Accent) || ReferenceEquals(s.Fill, p.AccentText)) && !Lit.TryGetValue(s, out _):
                Lit.Add(s, new Kept { Brush = s.Fill });
                s.Fill = Palette.OffWhiteBrush;
                return;
            case SmoothBorder b when (ReferenceEquals(b.Background, p.Key) || ReferenceEquals(b.Background, p.Dew.Kbd)) && !Lit.TryGetValue(b, out _):
                Lit.Add(b, new Kept { Brush = b.Background, Bottom = b.BottomLine });
                b.Background = p.Dew.KeySel;
                b.BottomLine = null;
                break;
            case SmoothBorder b when (ReferenceEquals(b.Background, p.Tile) || ReferenceEquals(b.Background, p.AccentSoft)) && !Lit.TryGetValue(b, out _):
                Lit.Add(b, new Kept { Brush = b.Background, Bottom = b.BottomLine });
                b.Background = p.Dew.TileSel;
                break;
            case Image:
                return;
        }
        Each(el, Light);
    }

    private static void Restore(DependencyObject el)
    {
        if (Lit.TryGetValue(el, out var k))
        {
            Lit.Remove(el);
            switch (el)
            {
                // a colour set meanwhile by its owner (a live accessory's) stays
                case TextBlock t when ReferenceEquals(t.Foreground, Palette.OffWhiteBrush):
                    t.Foreground = k.Brush;
                    return;
                case Shape s when ReferenceEquals(s.Fill, Palette.OffWhiteBrush):
                    s.Fill = k.Brush;
                    return;
                case SmoothBorder b:
                    b.Background = k.Brush;
                    b.BottomLine = k.Bottom;
                    break;
            }
        }
        if (el is TextBlock or Shape or Image) return;
        Each(el, Restore);
    }

    private static void Each(DependencyObject el, System.Action<DependencyObject> f)
    {
        if (el is not Visual) return;
        int n = VisualTreeHelper.GetChildrenCount(el);
        for (int i = 0; i < n; i++) f(VisualTreeHelper.GetChild(el, i));
    }
}
