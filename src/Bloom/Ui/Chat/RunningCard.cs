using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Bloom.Ai;

namespace Bloom.Ui;

/// The command an answer's thread runs now, with how long it has taken. The seconds go on only while
/// the card is on screen; one whose start Bloom does not know shows no time.
internal sealed class RunningCard : SmoothBorder
{
    private const double RingSize = 18, RingWide = 2, Line = 13.5, Small = 12.5, Time = 21;

    private readonly RunningCommand command;
    private readonly TextBlock? time;
    private readonly MinimizedWatch? window;
    private DispatcherTimer? tick;

    public RunningCard(RunningCommand command)
    {
        this.command = command;
        Background = Theme.P.Pane;
        Role = () => Radii.Block;
        Padding = new Thickness(12, 0, 20, 0);
        ToolTip = command.Line;
        var ring = ChatStrip.Tile(new WorkRing(RingSize, RingWide, Theme.P.Text));
        var line = Theme.T(FirstLine(command.Line), Line, Theme.P.Text);
        line.FontFamily = Theme.Mono;
        line.LineHeight = 19;
        var says = Theme.T(Tr("명령 실행 중", "Running command"), Small, Theme.P.TextFaint);
        says.LineHeight = 18;
        if (command.Began is not null) time = Figure.Of("", Time, Theme.P.Text);
        Child = new ChatStrip(ring, line, says, time);
        if (command.Began is null) return;
        Say();
        window = new MinimizedWatch(this, Follow);
        IsVisibleChanged += (_, _) => Follow();
    }

    /// The command the card is about: a command seen again without its start is the same one.
    public bool Shows(RunningCommand other) => other.Id == command.Id && other.Began == command.Began;

    private static string FirstLine(string text) => text.Split('\n', 2)[0].TrimEnd();

    /// The seconds go on while someone can see them.
    private void Follow()
    {
        if (!IsVisible || window!.Minimized)
        {
            tick?.Stop();
            return;
        }
        if (tick is null)
        {
            tick = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            tick.Tick += (_, _) => Say();
        }
        Say();
        tick.Start();
    }

    /// The next update falls on the next whole second.
    private void Say()
    {
        var gone = DateTime.UtcNow - command.Began!.Value;
        if (gone < TimeSpan.Zero) gone = TimeSpan.Zero; // T3's clock a little ahead
        if (tick is not null) tick.Interval = TimeSpan.FromMilliseconds(1000 - gone.Milliseconds);
        Figure.Set(time!, gone.TotalHours < 1 ? $"{gone.Minutes}:{gone.Seconds:00}" : $"{(int)gone.TotalHours}:{gone.Minutes:00}:{gone.Seconds:00}");
    }
}
