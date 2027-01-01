using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Bloom.Ai;

namespace Bloom.Ui;

/// The command an answer's thread runs now, on one line with how long it has taken. The seconds go on only while
/// the card is on screen; one whose start Bloom does not know shows no time.
internal sealed class RunningCard : SmoothBorder
{
    private const double Tall = 44, Side = 14, Gap = 10, RingSize = 15, RingWide = 2, Line = TextSize.Aside, Small = 12;

    private readonly RunningCommand command;
    private readonly TextBlock? time;
    private readonly MinimizedWatch? window;
    private DispatcherTimer? tick;

    public RunningCard(RunningCommand command)
    {
        this.command = command;
        Background = Theme.P.Pane;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Block;
        MinHeight = Tall;
        Padding = new Thickness(Side, 0, Side, 0);
        ToolTip = command.Line;
        var cells = new DockPanel();
        cells.Children.Add(new WorkRing(RingSize, RingWide, Theme.P.Accent) { Margin = new Thickness(0, 0, Gap, 0), VerticalAlignment = VerticalAlignment.Center });
        if (command.Began is not null)
        {
            time = Theme.T("", Small, Theme.P.TextDim, Theme.Regular, false);
            Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
            AtEnd(time);
        }
        // the command's own room comes after what is at the end, and is what gives way
        AtEnd(Theme.T(Tr("명령 실행 중", "Running command"), Small, Theme.P.TextFaint, Theme.Regular, false));
        var line = Theme.T(FirstLine(command.Line), Line, Theme.P.Text);
        line.FontFamily = Theme.Mono;
        cells.Children.Add(line);
        Child = cells;
        if (command.Began is null) return;
        Say();
        window = new MinimizedWatch(this, Follow);
        IsVisibleChanged += (_, _) => Follow();

        void AtEnd(TextBlock words)
        {
            words.Margin = new Thickness(Gap, 0, 0, 0);
            DockPanel.SetDock(words, Dock.Right);
            cells.Children.Add(words);
        }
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
        time!.Text = gone.TotalHours < 1 ? $"{gone.Minutes}:{gone.Seconds:00}" : $"{(int)gone.TotalHours}:{gone.Minutes:00}:{gone.Seconds:00}";
    }
}
