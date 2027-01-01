using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Search;

namespace Bloom.Ui;

/// One scrollable agenda for the picked date and the reminders that follow it. The two sections keep their
/// keyboard order even where a card from tomorrow fits beside today's last one.
internal sealed class DayHead(DateTime day, string title, string about, Action<DateTime> pick)
{
    private const double Head = 24, Below = 8, Gap = 10;
    internal const double Band = LauncherSpace.BareTop + Head + Below + CalendarCard.Height + Gap;
    private UniformGrid cards = null!;

    // Reserve a complete first row of cards and room for six rows of dates below the controls.
    internal static bool Above(Size room) => room.Width >= 640 && room.Height >= Band + 304;

    public Panel In(Panel list)
    {
        var head = new DockPanel { Height = Head, Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, Below) };
        var steps = new StackPanel { Orientation = Orientation.Horizontal };
        steps.Children.Add(Adjacent(G.Left, day.AddDays(-1)));
        steps.Children.Add(Adjacent(G.Right, day.AddDays(1)));
        DockPanel.SetDock(steps, Dock.Right);
        head.Children.Add(steps);
        var upcoming = Theme.Label(Tr("다음 일정", "Upcoming"), TextSize.Note, Theme.P.TextDim, Theme.Medium);
        upcoming.Margin = new Thickness(0, 0, 8, 0);
        head.Children.Add(upcoming);
        var date = Theme.Label(title, TextSize.Note, Theme.P.Text, Theme.Medium, ellipsis: true);
        date.ToolTip = $"{title}, {about}";
        head.Children.Add(date);
        var note = Theme.Label(about, TextSize.Small, Theme.P.TextFaint, ellipsis: true);
        note.Margin = new Thickness(8, 0, 4, 0);
        head.Children.Add(note);
        list.Children.Add(head);

        double side = LauncherSpace.Side - Gap / 2;
        cards = new UniformGrid { Columns = 1, Margin = new Thickness(side, -Gap / 2, side, -Gap / 2) };
        var deck = cards;
        head.SizeChanged += (_, e) =>
        {
            bool wide = e.NewSize.Width >= 500;
            deck.Columns = wide ? 2 : 1;
            upcoming.Visibility = note.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        };
        list.Children.Add(deck);
        return deck;
    }

    // In always runs first, including on days with only the empty message.
    public Panel After(Panel _) => cards;

    public static Thickness CardMargin => CardRow.Margins(Gap);

    private InvokeBorder Adjacent(char glyph, DateTime target)
    {
        string name = target.ToString("D", Culture);
        var step = new InvokeBorder(() => pick(target))
        {
            Width = Head,
            Height = Head,
            Role = () => Radii.Control(Head),
            Child = Theme.Glyph(glyph, TextSize.Least, Theme.P.TextDim),
            ToolTip = name,
        };
        AutomationProperties.SetName(step, name);
        step.TakePointer(plane: true);
        step.TakeKeyboard();
        return step;
    }
}
