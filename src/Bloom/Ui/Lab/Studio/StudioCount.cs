using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// A small count in the right column: − n + from `min` to `max`.
internal sealed class StudioCount : StackPanel
{
    private const double Side = 28, Middle = 20;

    private readonly int min, max;
    private readonly Action<int> changed;
    private readonly TextBlock number = Theme.T("", TextSize.Row, Theme.P.Text, Theme.Semi, false);
    private readonly SmoothBorder fewer, more;
    private int value;

    public StudioCount(int value, int min, int max, Action<int> changed)
    {
        (this.min, this.max, this.changed) = (min, max, changed);
        this.value = Math.Clamp(value, min, max);
        Orientation = Orientation.Horizontal;
        fewer = StudioLook.Key(G.Minus, Tr("줄이기", "Fewer"), _ => Set(this.value - 1), Side, tile: true, mark: 10);
        more = StudioLook.Key(G.Add, Tr("늘리기", "One more"), _ => Set(this.value + 1), Side, tile: true, mark: 10);
        number.Width = Middle;
        number.TextAlignment = TextAlignment.Center;
        Children.Add(fewer);
        Children.Add(number);
        Children.Add(more);
        Paint();
    }

    private void Set(int next)
    {
        next = Math.Clamp(next, min, max);
        if (next == value) return;
        value = next;
        Paint();
        changed(value);
    }

    private void Paint()
    {
        number.Text = value.ToString(CultureInfo.InvariantCulture);
        fewer.IsEnabled = value > min;
        more.IsEnabled = value < max;
        fewer.Opacity = fewer.IsEnabled ? 1 : ButtonLook.Unusable;
        more.Opacity = more.IsEnabled ? 1 : ButtonLook.Unusable;
    }
}
