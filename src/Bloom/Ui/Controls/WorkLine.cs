using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// The working line under the search field: one accent segment sweeping while something runs.
internal sealed class WorkLine : Canvas
{
    private readonly Rectangle seg;
    private readonly TranslateTransform move = new();
    private readonly MinimizedWatch window;
    private AnimationClock? sweep;
    private bool on;

    public WorkLine()
    {
        Height = 2;
        ClipToBounds = true;
        IsHitTestVisible = false;
        // Only the opacity is fixed. The ink follows a change of theme even during a long task.
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        fade.GradientStops.Add(new GradientStop(Palette.OffWhite, 0.5));
        fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        fade.Freeze();
        seg = new Rectangle { Width = 180, Height = 2, Fill = Theme.P.Accent, OpacityMask = fade, RenderTransform = move, Visibility = Visibility.Collapsed };
        Children.Add(seg);
        SizeChanged += (_, _) =>
        {
            if (!on) return;
            if (OnScreen) Run();
            else Rest();
        };
        // a hidden or minimized window draws nothing, but its animations still tick: the sweep runs only while the line
        // is on screen, and a window maximized or restored leaves a running sweep as it is
        IsVisibleChanged += (_, _) => Shown();
        window = new MinimizedWatch(this, Shown);
    }

    private bool OnScreen => IsVisible && ActualWidth > 0 && ActualHeight > 0 && !window.Minimized;

    private void Shown()
    {
        if (!on) return;
        if (OnScreen)
        {
            if (seg.Visibility != Visibility.Visible || (sweep is not null) != Motion.Moves) Run();
        }
        else if (seg.Visibility == Visibility.Visible) Rest();
    }

    public bool Working
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            if (on && OnScreen) Run();
            else Rest();
        }
    }

    private void Rest()
    {
        Motion.Repeat(move, TranslateTransform.XProperty, ref sweep, null);
        seg.Visibility = Visibility.Collapsed;
    }

    private void Run()
    {
        seg.Visibility = Visibility.Visible;
        double w = ActualWidth;
        if (!Motion.Moves)
        {
            Motion.Repeat(move, TranslateTransform.XProperty, ref sweep, null);
            move.X = (w - seg.Width) / 2; // a still line in the middle
            return;
        }
        Motion.Repeat(move, TranslateTransform.XProperty, ref sweep, new DoubleAnimation(-seg.Width, w, TimeSpan.FromMilliseconds(1300)));
    }
}
