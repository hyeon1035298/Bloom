using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A value on a line of settings: WideSlider at one width, the value written before it. Dragging it moves the value
/// (Moved, every change); letting go keeps it (Picked).
internal sealed class LevelSlider : StackPanel
{
    public const double LineWide = 150, LineTall = 24, WordsWide = 38, WordsGap = 10;

    private readonly int min, max;
    private readonly Func<int, string> label;
    private readonly TextBlock text;
    private readonly WideSlider slider;
    public int Value => slider.Value;
    public event Action<int>? Moved, Picked;

    public LevelSlider(int value, int min, int max, Func<int, string> label)
    {
        this.min = min;
        this.max = max;
        this.label = label;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        text = Words(TextAlignment.Right);
        text.Width = WordsWide;
        slider = new WideSlider(value, null, min, max) { Width = LineWide, Height = LineTall };
        slider.Moved += v =>
        {
            Say();
            Moved?.Invoke(v);
        };
        slider.Settled += () => Picked?.Invoke(Value);
        Children.Add(text);
        Children.Add(slider);
        Say();
    }

    /// The value's own words, before the line.
    internal static TextBlock Words(TextAlignment to)
    {
        var t = Theme.T("", 12, Theme.P.TextDim, Theme.Medium, false);
        t.TextAlignment = to;
        t.Margin = new Thickness(0, 0, WordsGap, 0);
        return t;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SliderPeer(this, min, max, () => Value, () => text.Text, Pick);

    private void Pick(int v)
    {
        slider.Value = v;
        Say();
        Moved?.Invoke(Value);
        Picked?.Invoke(Value);
    }

    /// On the board the slider itself takes the keys. In settings its row supplies the step and owns the arrows.
    public void TakeKeyboard()
    {
        TutorialParts.TabStop(this, Radii.Row);
        KeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            int? next = e.Key switch
            {
                Key.Left or Key.Down => Math.Max(min, Value - 1),
                Key.Right or Key.Up => Math.Min(max, Value + 1),
                Key.Home => min,
                Key.End => max,
                _ => null,
            };
            if (next is null) return;
            e.Handled = true;
            if (next != Value) Pick(next.Value);
        };
    }

    /// A thin upright mark on the line at `v` (where a reading is now, beside the value being set).
    public void Mark(int v) => slider.Mark = v;

    /// Moves it by `delta` (←→ on the row) and returns where it went.
    public int Step(int delta)
    {
        slider.Value = Value + delta;
        Say();
        return Value;
    }

    private void Say()
    {
        text.Text = label(Value);
        SliderPeer.Changed(this);
    }
}
