using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// 반복 횟수 on a start panel: the label, − n + (HomeViews.Stepper) from Min to Max and, when asked, "기본 1". What a round
/// is differs by kind (a redrawing, a correction, a fix), so the row's tip says it.
internal sealed class LabRoundsRow : StackPanel
{
    public const int Min = 1, Max = 5, Default = 1;

    private const double LabelGap = 10;

    private readonly ContentControl stepper = new() { VerticalAlignment = VerticalAlignment.Center };
    private int value;

    /// The count was changed by the user.
    public event Action<int>? Changed;

    /// `tip`: what one round does in this experiment; `note`: "기본 1" after the stepper.
    public LabRoundsRow(int value, string tip, bool note = true)
    {
        this.value = Math.Clamp(value, Min, Max);
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip = tip;
        Children.Add(Word(Tr("반복 횟수", "Repeats"), Theme.P.TextDim, new Thickness(0, 0, LabelGap, 0)));
        Children.Add(stepper);
        if (note) Children.Add(Word(Tr($"기본 {Default}", $"Default {Default}"), Theme.P.TextFaint, new Thickness(LabelGap, 0, 0, 0)));
        Paint();
    }

    public int Value
    {
        get => value;
        set
        {
            this.value = Math.Clamp(value, Min, Max);
            Paint();
        }
    }

    /// The count stays as it is (the run has started): dimmed and deaf.
    public void Lock(bool locked)
    {
        IsHitTestVisible = !locked;
        Opacity = locked ? 0.6 : 1;
    }

    private void Paint()
    {
        var s = HomeViews.Stepper(value, Min, Max, n =>
        {
            value = n;
            Paint();
            Changed?.Invoke(n);
        }, (Tr($"반복 횟수 ({Min}–{Max})", $"Repeats ({Min}–{Max})"), Tr("횟수 줄이기", "Fewer repeats"), Tr("횟수 늘리기", "More repeats")));
        s.VerticalAlignment = VerticalAlignment.Center;
        stepper.Content = s;
    }

    private static TextBlock Word(string text, System.Windows.Media.Brush ink, Thickness margin)
    {
        var t = Theme.T(text, 12, ink, Theme.Regular, false);
        t.VerticalAlignment = VerticalAlignment.Center;
        t.Margin = margin;
        return t;
    }
}
