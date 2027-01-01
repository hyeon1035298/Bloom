using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The screen picker's keys, a thin bar hanging from the top edge of each screen: what a click and each key do, in
/// groups, the sample size in use lit in the accent; in a pick of several, Shift+click beside the click, and Esc ends
/// with the colours collected once there are some. Drawn dark on any theme, over the screen.
internal sealed class PickKeys
{
    /// The bar's height and the gap between a group's rule and its neighbours.
    private const double BarHeight = 36, GroupGap = 13;

    public readonly SmoothBorder Root;
    private readonly Dictionary<int, (SmoothBorder cap, TextBlock label)> sizes = new();
    private readonly TextBlock escSay;

    /// The sizes the keys 1, 3, 5 sample, in order; `several`: Shift+click collects.
    public PickKeys(IReadOnlyList<int> sampleSizes, bool several)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var click = (new[] { Tr("클릭", "Click") }, Tr("색 찍기", "Pick color"));
        row.Children.Add(several ? Group(false, click, (new[] { Tr("Shift+클릭", "Shift+Click") }, Tr("색 모으기", "Collect"))) : Group(false, click));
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
        var esc = Group(true, (new[] { "Esc" }, Tr("취소", "Cancel")));
        escSay = (TextBlock)esc.Children[^1];
        row.Children.Add(esc);
        Root = new SmoothBorder
        {
            Height = BarHeight,
            Background = DrawTheme.Plane,
            BorderBrush = DrawTheme.PlaneEdge,
            BorderThickness = new Thickness(1, 0, 1, 1),
            Role = () => new CornerRadius(0, 0, Radii.Menu.BottomRight, Radii.Menu.BottomLeft),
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
            cap.Background = on ? Theme.P.Main : DrawTheme.Chosen;
            label.Foreground = on ? Theme.P.MainInk : DrawTheme.Named;
        }
    }

    /// Colours are collected (`some`): Esc ends the pick with them rather than calling it off.
    public void Collecting(bool some) => escSay.Text = some ? Tr("끝내기", "Finish") : Tr("취소", "Cancel");

    /// A group of keys and what they do (more than one pair: side by side, a little apart), after a rule (`ruled`).
    private static StackPanel Group(bool ruled, params (string[] keys, string say)[] pairs)
    {
        var g = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (ruled)
        {
            g.Children.Add(new Border { Width = 1, Height = 18, Background = DrawTheme.Rule, Margin = new Thickness(GroupGap, 0, GroupGap, 0) });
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
        var t = Theme.T(text, DrawTheme.LabelSize, DrawTheme.Bright, Theme.Regular, false);
        t.VerticalAlignment = VerticalAlignment.Center;
        t.Margin = new Thickness(8, 0, 0, 0);
        return t;
    }

    private static (SmoothBorder cap, TextBlock label) Cap(string key)
    {
        var cap = Keys.Cap(key);
        // The keys lie on a dark bar even in a light window.
        cap.Look = null;
        cap.Background = DrawTheme.Chosen;
        cap.Margin = new Thickness(0, 0, Keys.Gap, 0);
        var label = (TextBlock)cap.Child;
        label.Foreground = DrawTheme.Named;
        return (cap, label);
    }
}
