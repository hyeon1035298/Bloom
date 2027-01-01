using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// A chosen row, card or cell lies on a plane a step past what is under it (Palette.Selected), so what
/// is on it takes a step too: an icon's tile, a key cap and a button turn to Palette.TileOn and a segmented choice's
/// well to Palette.SegWellOn, or they would melt into the plane; faint words turn dim, and the ink on
/// those tiles and caps turns to the text colour. Each element's own colours are kept while it is lit and given back when
/// it is let go; pictures and coloured marks stay as they are.
internal static class SelectedTone
{
    private sealed record Kept(Brush? Own, Brush Given);

    private static readonly ConditionalWeakTable<DependencyObject, Kept> Lit = new();

    /// In a contrast theme every row has the same paper. Mark its inside edge without moving its words.
    public static void Outline(DrawingContext dc, Size size, CornerRadius corners)
    {
        const double width = 2;
        if (Theme.P.ContrastTheme && size.Width > width && size.Height > width)
            dc.DrawGeometry(null, new Pen(Theme.P.Mark, width), SmoothBorder.Stroke(size, corners, width));
    }

    /// Lights (`on`) or lets go of what is under `root`, itself included.
    public static void Set(DependencyObject root, bool on)
    {
        if (on) Light(root);
        else Restore(root);
    }

    /// The colours or the style changed under a chosen `root`: lit again for what it has now.
    public static void Again(DependencyObject root)
    {
        Restore(root);
        Light(root);
    }

    private static void Light(DependencyObject el)
    {
        var p = Theme.P;
        switch (el)
        {
            case TextBlock t:
                if (Lit.TryGetValue(t, out _)) return;
                var given = ReferenceEquals(t.Foreground, p.TextFaint) || ReferenceEquals(t.Foreground, p.TextOnFrame) || ReferenceEquals(t.Foreground, p.TileOff) ? p.TextDim : ReferenceEquals(t.Foreground, p.TileFg) || ReferenceEquals(t.Foreground, p.KeyFg) ? p.Text : null;
                if (given is null) return;
                Lit.Add(t, new Kept(t.Foreground, given));
                t.Foreground = given;
                return; // its inlines take its colour
            case SmoothBorder b when Step(b.Background, p) is { } step && !Lit.TryGetValue(b, out _):
                Lit.Add(b, new Kept(b.Background, step));
                b.Background = step;
                break;
            case Image:
                return;
        }
        // The shared plate owns its own ink; only its well is part of the enclosing row.
        if (el is Segmented) return;
        Each(el, Light);
    }

    /// What a fill turns to on the chosen plane; null: it stays.
    private static SolidColorBrush? Step(Brush? fill, Palette p) =>
        ReferenceEquals(fill, p.Tile) || ReferenceEquals(fill, p.Key) || ReferenceEquals(fill, p.Btn) ? p.TileOn
        : ReferenceEquals(fill, p.BtnHover) ? p.TileOnHover
        : ReferenceEquals(fill, p.SegWell) ? p.SegWellOn
        : null;

    /// A button may already have been under the pointer when its row was chosen.
    public static void Rested(SmoothBorder b)
    {
        if (!Lit.TryGetValue(b, out var k)) return;
        if (ReferenceEquals(b.Background, k.Own)) b.Background = k.Given;
        else if (Step(b.Background, Theme.P) is { } step)
        {
            Lit.AddOrUpdate(b, new Kept(b.Background, step));
            b.Background = step;
        }
    }

    private static void Restore(DependencyObject el)
    {
        if (Lit.TryGetValue(el, out var k))
        {
            Lit.Remove(el);
            // a colour set meanwhile by its owner stays
            if (el is TextBlock t && ReferenceEquals(t.Foreground, k.Given)) t.Foreground = k.Own;
            else if (el is SmoothBorder b && ReferenceEquals(b.Background, k.Given)) b.Background = k.Own;
        }
        if (el is TextBlock or Image or Segmented) return;
        Each(el, Restore);
    }

    private static void Each(DependencyObject el, System.Action<DependencyObject> f)
    {
        if (el is not Visual) return;
        int n = VisualTreeHelper.GetChildrenCount(el);
        for (int i = 0; i < n; i++) f(VisualTreeHelper.GetChild(el, i));
    }
}
