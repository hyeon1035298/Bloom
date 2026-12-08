using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// While an experiment runs: the picture it works on (when there is one), a line saying what is going on (when the
/// screen has one to say), the sweeping work line and how long the run has taken.
internal sealed class LabWorkingPanel : StackPanel
{
    private const double ThumbMax = 360, LineWidth = 220;

    private readonly Image thumb = new() { Stretch = Stretch.Uniform, MaxHeight = ThumbMax, MaxWidth = ThumbMax, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly WorkLine work = new() { Width = LineWidth, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock clock = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular, false);
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime? since;

    public LabWorkingPanel(string? text = null)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(thumb);
        if (text is not null)
        {
            var line = Theme.T(text, 13, Theme.P.TextDim, Theme.Regular, false);
            line.Margin = new Thickness(0, 16, 0, 0);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(line);
        }
        Children.Add(work);
        clock.Margin = new Thickness(0, 10, 0, 0);
        clock.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(clock);
        tick.Tick += (_, _) => ShowClock();
        // the clock ticks only while it can be seen
        IsVisibleChanged += (_, _) => Tick();
    }

    /// m:ss, as the lab's running lines count time.
    public static string Clock(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    /// Shows the picture worked on (none: null) and, with `startedAt`, how long ago the run started; the work line sweeps
    /// while the panel is on screen.
    public void Show(ImageSource? picture, DateTime? startedAt = null)
    {
        thumb.Source = picture;
        since = startedAt;
        ShowClock();
        Tick();
        work.Working = true;
    }

    public void Rest()
    {
        since = null;
        Tick();
        work.Working = false;
    }

    private void Tick() => tick.IsEnabled = since is not null && IsVisible;

    private void ShowClock()
    {
        clock.Visibility = since is null ? Visibility.Collapsed : Visibility.Visible;
        if (since is { } t) clock.Text = Clock(DateTime.Now - t);
    }
}
