using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// 반복 횟수: a number with − and + on a well, within Min and Max (how many fix rounds a run may take).
internal sealed class TasteRoundsStepper : SmoothBorder
{
    public const int Min = 1, Max = 5, Default = 1;

    private readonly TextBlock number;
    private int value = Default;

    public event Action<int>? Changed;

    public TasteRoundsStepper()
    {
        Background = Theme.P.Well;
        Role = () => Radii.Control(8, 28);
        Height = 28;
        Padding = new Thickness(2);
        VerticalAlignment = VerticalAlignment.Center;
        number = Theme.Label(value.ToString(), 12.5, Theme.P.Text, Theme.Medium);
        number.MinWidth = 24;
        number.TextAlignment = TextAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Button(G.Minus, -1));
        row.Children.Add(number);
        row.Children.Add(Button(G.Add, 1));
        Child = row;
    }

    public int Value
    {
        get => value;
        set
        {
            this.value = Math.Clamp(value, Min, Max);
            number.Text = this.value.ToString();
        }
    }

    /// The control stays as it is (a run is under way or over).
    public void Lock(bool locked)
    {
        IsHitTestVisible = !locked;
        Opacity = locked ? 0.6 : 1;
    }

    private SmoothBorder Button(char glyph, int step)
    {
        var b = new SmoothBorder
        {
            Width = 24,
            Height = 24,
            Role = () => Radii.Control(6, 24),
            Cursor = Cursors.Hand,
            Background = System.Windows.Media.Brushes.Transparent,
            Child = Theme.Glyph(glyph, 10, Theme.P.TextDim),
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = System.Windows.Media.Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            int before = value;
            Value = value + step;
            if (value != before) Changed?.Invoke(value);
            e.Handled = true;
        };
        return b;
    }
}
