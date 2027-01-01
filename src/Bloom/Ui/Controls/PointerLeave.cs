using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Native;

namespace Bloom.Ui;

/// Tells what is pressed that the pointer left only when it did. WPF says so a few milliseconds after a press that is
/// the first the window hears of the pointer (one set down on it by a program, with no move before), and a few
/// milliseconds on that it is back, with the pointer where it was: measured for 17 of 23 such presses and for none of 7
/// that a move came before. Letting the press go there lost the click.
internal sealed class PointerLeave
{
    /// How long a press waits to be told the pointer is back. Over five times the longest that took when measured
    /// (1.7 to 8.6 ms), and less than a press takes to its release.
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(50);

    /// Windows' word on whether the pointer is on an element.
    internal static Func<FrameworkElement, bool> Stays = On;

    private readonly FrameworkElement on;
    private readonly Func<bool> pressed;
    private readonly Action left;
    private DispatcherTimer? wait;

    /// Told during a press that the pointer left, which it had not, and not yet told it is back.
    public bool Away { get; private set; }

    private PointerLeave(FrameworkElement on, Func<bool> pressed, Action left)
    {
        (this.on, this.pressed, this.left) = (on, pressed, left);
        on.MouseEnter += (_, _) => Back();
        on.MouseLeave += Leave;
    }

    /// `left` runs for a leave of `on` that is the pointer's: at once, or when the wait for the pointer to be back is over.
    /// `pressed`: a press is on it now. Until then only `left` is held back: others that listen to `on` hear the leave.
    public static PointerLeave Watch(FrameworkElement on, Func<bool> pressed, Action left) => new(on, pressed, left);

    private void Leave(object sender, MouseEventArgs e)
    {
        // Such a leave has the pointer over nothing at all to WPF, not over what covers the element or took the mouse
        // from it, and on the element still to Windows.
        if (pressed() && Mouse.DirectlyOver is null && Stays(on))
        {
            Away = true;
            wait ??= Timer();
            wait.Start();
        }
        else Gone();
    }

    /// After what waits of the mouse, so that a release the window was slow to come to is not taken for none.
    private DispatcherTimer Timer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = Wait };
        timer.Tick += (_, _) =>
        {
            if (Away) Gone();
            else timer.Stop();
        };
        return timer;
    }

    private void Back()
    {
        Away = false;
        wait?.Stop();
    }

    private void Gone()
    {
        Back();
        left();
    }

    private static bool On(FrameworkElement element)
    {
        if (PresentationSource.FromVisual(element) is null || !Win32.GetCursorPos(out var at)) return false;
        var p = element.PointFromScreen(new Point(at.X, at.Y));
        return p.X >= 0 && p.Y >= 0 && p.X < element.ActualWidth && p.Y < element.ActualHeight;
    }
}
