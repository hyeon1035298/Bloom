using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The screen picker's keys, a thin bar hanging from the top edge of each screen: what a click and each key do, in
/// groups, the sample size in use lit in the accent. Drawn dark on any theme, over the screen.
internal sealed class PickKeys
{
    private static readonly SolidColorBrush Face = Frozen(Color.FromArgb(0xF0, 0x18, 0x18, 0x1B)), Edge = Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush Rule = Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), CapFill = Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush CapInk = Frozen(Color.FromRgb(0xD4, 0xD4, 0xD8)), Words = Frozen(Color.FromRgb(0xEC, 0xED, 0xEE));

    /// The bar's height and the gap between a group's rule and its neighbours.
    private const double BarHeight = 36, GroupGap = 13;

    public readonly SmoothBorder Root;
    private readonly Dictionary<int, (SmoothBorder cap, TextBlock label)> sizes = new();

    /// The sizes the keys 1, 3, 5 sample, in order.
    public PickKeys(IReadOnlyList<int> sampleSizes)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Group(false, (new[] { Tr("클릭", "Click") }, Tr("색 찍기", "Pick color"))));
        row.Children.Add(Group(true, (new[] { "←", "↑", "↓", "→" }, Tr("한 칸씩", "Nudge")), (new[] { "Shift" }, Tr("10칸", "10 px"))));
        var size = Group(true);
        foreach (int s in sampleSizes)
        {
            var (cap, label) = Cap(s.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sizes[s] = (cap, label);
            size.Children.Add(cap);
        }
        size.Children.Add(Say(Tr("찍는 범위", "Sample size")));
        row.Children.Add(size);
        row.Children.Add(Group(true, (new[] { Tr("휠", "Wheel") }, Tr("확대/축소", "Zoom"))));
        row.Children.Add(Group(true, (new[] { "Esc" }, Tr("취소", "Cancel"))));
        Root = new SmoothBorder
        {
            Height = BarHeight,
            Background = Face,
            BorderBrush = Edge,
            BorderThickness = new Thickness(1, 0, 1, 1),
            CornerRadius = new CornerRadius(0, 0, 10, 10),
            Padding = new Thickness(14, 0, 14, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
            Child = row,
        };
    }

    /// The sample size in use, its key lit.
    public void Sample(int size)
    {
        foreach (var (s, (cap, label)) in sizes)
        {
            bool on = s == size;
            cap.Background = on ? Theme.P.Accent : CapFill;
            label.Foreground = on ? Theme.P.AccentInk : CapInk;
        }
    }

    /// A group of keys and what they do (more than one pair: side by side, a little apart), after a rule (`ruled`).
    private static StackPanel Group(bool ruled, params (string[] keys, string say)[] pairs)
    {
        var g = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (ruled)
        {
            g.Children.Add(new Border { Width = 1, Height = 18, Background = Rule, Margin = new Thickness(GroupGap, 0, GroupGap, 0) });
        }
        for (int i = 0; i < pairs.Length; i++)
        {
            foreach (string k in pairs[i].keys) g.Children.Add(Cap(k).cap);
            var say = Say(pairs[i].say);
            if (i < pairs.Length - 1) say.Margin = new Thickness(8, 0, 10, 0);
            g.Children.Add(say);
        }
        return g;
    }

    private static TextBlock Say(string text)
    {
        var t = Theme.T(text, 12.5, Words, Theme.Medium, false);
        t.VerticalAlignment = VerticalAlignment.Center;
        t.Margin = new Thickness(8, 0, 0, 0);
        return t;
    }

    private static (SmoothBorder cap, TextBlock label) Cap(string key)
    {
        var label = Theme.T(key, 11, CapInk, Theme.Medium, false);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var cap = new SmoothBorder { MinWidth = 20, Height = 20, Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(5), Background = CapFill, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Child = label };
        return (cap, label);
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
