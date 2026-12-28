using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The lesser steps under a preview (폴더 열기, 경로 복사): quiet buttons that share the row's width, each as wide as its
/// words and keys need plus an equal part of what is left. Where they do not fit in KeyedLines they leave their keys out,
/// and what still has no room goes on in a line under them, shared out the same way.
internal sealed class QuietRow : Panel
{
    private const double Gap = 8;

    private static readonly Size Unbound = new(double.PositiveInfinity, double.PositiveInfinity);

    /// Up to this many lines the buttons keep their keys. Set before Show.
    public int KeyedLines { get; set; } = 1;

    /// The buttons of `steps` in their order, under the short name of each (ActionItem.SideLabel) where it has one, with
    /// the whole one in the tooltip; a press gives the step to `run`.
    public void Show(IReadOnlyList<ActionItem>? steps, Action<ActionItem> run)
    {
        Children.Clear();
        withKeys.Clear();
        keysShown = true;
        if (steps is null) return;
        foreach (var step in steps)
        {
            var b = ActionButton.Quiet(step.SideLabel ?? step.Title, step.Keys, () => run(step));
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (b.Child is FrameworkElement words) words.HorizontalAlignment = HorizontalAlignment.Center;
            if (step.SideLabel is not null) b.ToolTip = step.Title;
            Children.Add(b);
            b.Measure(Unbound);
            withKeys.Add(b.DesiredSize.Width);
        }
    }

    /// The buttons' lines in a row `width` wide: the first of each, the one past its last, and the width they need.
    private static IEnumerable<(int From, int To, double Need)> Lines(IReadOnlyList<double> buttons, double width)
    {
        int from = 0;
        double need = 0;
        for (int i = 0; i < buttons.Count; i++)
        {
            double w = buttons[i];
            if (i > from && need + Gap + w > width)
            {
                yield return (from, i, need);
                (from, need) = (i, 0);
            }
            need += (i > from ? Gap : 0) + w;
        }
        if (from < buttons.Count) yield return (from, buttons.Count, need);
    }

    private double[] Widths() => [.. InternalChildren.Cast<UIElement>().Select(b => b.DesiredSize.Width)];

    /// What each button needs with its keys, and whether the keys show: they go on a narrow launcher, where the actions
    /// panel still says them.
    private readonly List<double> withKeys = new();
    private bool keysShown = true;

    private void ShowKeys(bool on)
    {
        if (keysShown == on) return;
        keysShown = on;
        foreach (UIElement b in InternalChildren)
        {
            if (b is not Border { Child: Panel { Children: { Count: 2 } parts } }) continue;
            parts[1].Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            b.InvalidateMeasure(); // only what holds the keys knows of it yet: the button would answer with its old width
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // by the widths measured once (Show), never by what is measured here: that changes with the keys, and the two
        // would go on changing each other
        var keyed = Lines(withKeys, availableSize.Width).ToList();
        ShowKeys(keyed.Count <= KeyedLines && keyed.TrueForAll(l => l.Need <= availableSize.Width));
        foreach (UIElement b in InternalChildren) b.Measure(Unbound);
        double wide = 0;
        int lines = 0;
        foreach (var (_, _, need) in Lines(Widths(), availableSize.Width))
        {
            wide = Math.Max(wide, need);
            lines++;
        }
        return new Size(Math.Min(wide, availableSize.Width), lines == 0 ? 0 : lines * ActionButton.KeyedHeight + (lines - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach (var (from, to, need) in Lines(Widths(), finalSize.Width))
        {
            double x = 0, more = Math.Max(0, (finalSize.Width - need) / (to - from));
            for (int i = from; i < to; i++)
            {
                double w = InternalChildren[i].DesiredSize.Width + more;
                InternalChildren[i].Arrange(new Rect(x, y, Math.Min(w, Math.Max(0, finalSize.Width - x)), ActionButton.KeyedHeight));
                x += w + Gap;
            }
            y += ActionButton.KeyedHeight + Gap;
        }
        return finalSize;
    }
}
