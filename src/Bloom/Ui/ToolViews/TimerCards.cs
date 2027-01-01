using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The timer view's cards, and the calendar's countdown. Only the digits, the dial and the gauge change each second.
internal static class TimerCards
{
    public const double QuickGap = 8;
    private const double DayHeight = 104, Ruler = 10;

    /// The stage's gauge where it is a line, which lies in the middle of the ruler's height.
    private const double Thick = 8;

    /// The stage's measures: its height, the room over the steps and under the gauge, the digits' size, and how far the digits
    /// stand over the middle of what is left between the two.
    private sealed record StageForm(double Height, double Above, double Below, double Digits, double Lift);
    private static readonly StageForm Wide = new(142, 14, 15, 34, 3), Low = new(94, 9, 8, 25, 5);

    /// From the stage's line to what is on it, and how high its steps are.
    private const double StageSide = 15, StepHeight = 28;

    /// Where the name starts after the dial.
    private const double AfterDial = 9;

    /// What it is for and its steps over what is left of it, when it ends and how far it is along. `small`: the short
    /// launcher's, which has no heading over it, so a paused one says so here.
    public static Row Stage(ResultItem item, TimerEntry e, ActionItem pause, Action cancel, bool small, Action<string> pick)
    {
        var form = small ? Low : Wide;
        bool paused = e.PausedLeft is not null;
        string length = Tr($"{Timers.DurationText(TimerWords.Length(e))} 타이머", $"{Timers.DurationText(TimerWords.Length(e))} timer");
        var dial = new TimerDial { Fill = paused ? Theme.P.TextFaint : null, Margin = new Thickness(0, 0, AfterDial, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Theme.Label(e.Label, TextSize.Row, Theme.P.Text, Theme.Medium, ellipsis: true);
        var about = length == e.Label ? null : Theme.Label(length, TextSize.Aside, Theme.P.TextFaint, ellipsis: true);

        var stop = Step(Tr("취소", "Cancel"), cancel, '\0', Theme.P.TextDim);
        var hold = Step(pause.Title, pause.Run, pause.Glyph, Theme.P.Text, Theme.P.TextDim);
        CardRow.Outline(hold);
        var buttons = ActionButton.Line(stop, hold, MainStep(item.PrimaryLabel, () => item.Run?.Invoke()));
        buttons.VerticalAlignment = VerticalAlignment.Center;
        buttons.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(buttons, Dock.Right);
        DockPanel.SetDock(dial, Dock.Left);
        var top = new DockPanel { Height = StepHeight, Children = { buttons, dial } };
        top.Children.Add(about is null ? name : NameAndLength(name, about));

        var digits = new BigDigits("", form.Digits, Theme.P.Text, StyleForm.Now.Words.Figure) { VerticalAlignment = VerticalAlignment.Bottom, Beside = 150 };
        DockPanel.SetDock(digits, Dock.Left);
        var percent = Theme.Label("", 11.5, Theme.P.TextFaint, Theme.Medium, inBorder: true);
        percent.HorizontalAlignment = HorizontalAlignment.Center;
        Typography.SetNumeralAlignment(percent, FontNumeralAlignment.Tabular);
        var tag = new SmoothBorder { Child = percent, Background = Theme.P.Tile, Role = () => Radii.Key, Height = 18, MinWidth = TagWide, Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Bottom };
        var digit = DigitPlace(TagWide / 2);
        // as high as the digit's key cap, so that nothing moves as that comes
        var end = new Grid { Height = 20, VerticalAlignment = VerticalAlignment.Bottom, Children = { tag, digit } };
        DockPanel.SetDock(end, Dock.Right);
        var middle = new DockPanel { Margin = new Thickness(0, 0, 0, form.Lift), VerticalAlignment = VerticalAlignment.Center, Children = { end, digits } };
        var ends = Theme.T(!paused ? TimerWords.Ends(e.DueAt) : small ? item.Subtitle ?? "" : "", TextSize.Aside, Theme.P.TextFaint);
        ends.VerticalAlignment = VerticalAlignment.Bottom;
        ends.Margin = new Thickness(10, 0, 8, -3); // its letters stand on the digits' line
        middle.Children.Add(ends);

        var bar = new GaugeBar(Ruler, Thick);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bar, Dock.Bottom);
        var lines = new DockPanel { Children = { top, bar, middle } };
        var row = Seat(item, e, pick, form.Height, new Thickness(StageSide, form.Above, StageSide, form.Below), lines);
        row.Margin = default; // the column has the room at the sides
        row.Role = () => Radii.Pane;
        (row.CapPlace, row.CapOver) = (digit, tag);
        CardRow.Outline(row);
        row.OwnLook = on =>
        {
            row.Background = Theme.P.Pane;
            row.BorderBrush = Line(on);
        };
        row.OwnLook(false);

        int marked = -1;
        void Show()
        {
            digits.Text = Timers.LeftText(e.Left);
            double left = TimerWords.Share(e);
            dial.Share = bar.Share = left;
            int whole = (int)Math.Round(left * 100);
            if (whole == marked) return;
            marked = whole;
            percent.Text = $"{whole}%";
        }
        Show();
        if (!paused) row.Tick = Show;
        return row;
    }

    private const double TagWide = 40;

    /// A chosen card is told by its stronger line: a ground as far from the others' as a chosen row's would be the brightest
    /// thing of the view, where a card is always chosen.
    private static Brush Line(bool chosen) => chosen ? Theme.P.EdgeStrong : Theme.P.Rule;

    /// Where the digit that runs a row comes while Alt is held: over what it takes the place of, its middle `middle` from the
    /// end of the box both are in.
    public static Grid DigitPlace(double middle)
    {
        const double cap = 22;
        return new Grid { Width = Row.CapLead + cap, Margin = new Thickness(0, 0, middle - cap / 2, 0), HorizontalAlignment = HorizontalAlignment.Right };
    }

    /// The length goes on after the name, and is what gives way where there is room for one of them.
    private static Grid NameAndLength(TextBlock name, TextBlock length)
    {
        length.Margin = new Thickness(8, 0, 0, 0);
        var words = new Grid();
        words.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        words.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        words.SizeChanged += (_, x) => name.MaxWidth = x.NewSize.Width;
        Grid.SetColumn(length, 1);
        words.Children.Add(name);
        words.Children.Add(length);
        return words;
    }

    /// A step of the stage with no ground of its own, its glyph before the words (`mark`: the glyph's ink; null: the words').
    private static InvokeBorder Step(string label, Action run, char glyph, Brush ink, Brush? mark = null)
    {
        var words = Theme.Label(label, TextSize.Note, ink, Theme.Medium, inBorder: true);
        FrameworkElement face = words;
        if (glyph != '\0')
        {
            var icon = Theme.Glyph(glyph, 12, mark ?? ink);
            icon.Margin = new Thickness(0, 0, 6, 0);
            face = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, words } };
        }
        var b = new InvokeBorder(run) { Child = face, Height = StepHeight, Padding = new Thickness(10, 0, 10, 0), Role = () => Radii.Control(StepHeight) };
        AutomationProperties.SetName(b, label);
        b.TakePointer(plane: true);
        return b;
    }

    /// The step Enter takes, on the words' own colour. The footer names the key.
    private static InvokeBorder MainStep(string label, Action run)
    {
        // English says the plus itself ("+5 min")
        var b = Step(label, run, label.StartsWith('+') ? '\0' : G.Add, Theme.P.Solid);
        AutomationProperties.SetAcceleratorKey(b, Keys.Enter);
        b.Background = Theme.P.Text;
        ButtonPress.On(b, over => b.Background = over && !Theme.P.ContrastTheme
            ? new SolidColorBrush(ControlMotion.Mix(Theme.P.Text.Color, Theme.P.TextDim.Color, 0.25))
            : Theme.P.Text);
        return b;
    }

    /// In the day's narrow column the actions stay on Enter and in the menu.
    public static Row Day(ResultItem item, TimerEntry e, Action<string> pick)
    {
        var note = Caption(e.Label, TimerWords.Ends(e.DueAt))!;
        note.HorizontalAlignment = HorizontalAlignment.Right;
        note.Margin = new Thickness(10, 0, 0, 0);
        return Countdown(item, e, pick, DayHeight, TextSize.FigureSmall, new DockPanel(), note, _ => { });
    }

    /// Move the whole end time to a second line if it does not fit. Even a very long name gets just the first.
    private static FrameworkElement? Caption(string? first, string? end)
    {
        static TextBlock Part(string words) => Theme.T(words, TextSize.Note, Theme.P.TextDim);
        if (first is null) return end is null ? null : Part(end);
        if (end is null) return Part(first);
        var lead = Part(first + ",");
        lead.Margin = new Thickness(0, 0, 4, 0);
        return new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Children = { lead, Part(end) } };
    }

    private static Row Countdown(ResultItem item, TimerEntry e, Action<string> pick, double height, double size,
        DockPanel face, FrameworkElement words, Action<bool> chosen)
    {
        var digits = new BigDigits(Timers.LeftText(e.Left), size, Theme.P.Text, StyleForm.Now.Words.Figure)
        {
            VerticalAlignment = VerticalAlignment.Center,
            Beside = 78 + words.Margin.Left + words.Margin.Right,
        };
        face.Children.Add(digits);
        face.Children.Add(words);
        var bar = new GaugeBar(Ruler) { Share = TimerWords.Share(e) };
        DockPanel.SetDock(bar, Dock.Bottom);
        var row = Seat(item, e, pick, height, new Thickness(16), new DockPanel { Children = { bar, face } });
        CardRow.Dress(row, chosen, [words]);
        if (e.PausedLeft is null) row.Tick = () =>
        {
            digits.Text = Timers.LeftText(e.Left);
            bar.Share = TimerWords.Share(e);
        };
        return row;
    }

    /// The card of a countdown: a press beside its steps chooses it.
    private static Row Seat(ResultItem item, TimerEntry e, Action<string> pick, double height, Thickness pad, FrameworkElement lines)
    {
        var card = new Border { Background = Brushes.Transparent, Padding = pad, Child = lines };
        card.MouseLeftButtonUp += (_, x) =>
        {
            pick(item.Id);
            x.Handled = true;
        };
        var row = new Row(item, height)
        {
            Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0),
            Padding = default,
            ToolTip = $"{e.Label}, {item.Subtitle}",
        };
        CardRow.Fill(row, card);
        return row;
    }

    /// Quick Start shows when the timer would end if started now. `leads`: larger, where no timer runs over it.
    public static Row Quick(ResultItem item, TimeSpan length, bool leads, bool small)
    {
        const double plusMiddle = 16; // from the card's line at the right
        string Ends() => TimerWords.Ends(Timers.After(length));
        var name = Theme.T(Timers.DurationText(length), leads ? TextSize.Name : TextSize.Note, Theme.P.Text, leads ? StyleForm.Now.Words.Figure : Theme.Medium);
        var ends = Theme.T(Ends(), TextSize.Small, Theme.P.TextFaint);
        Typography.SetNumeralAlignment(ends, FontNumeralAlignment.Tabular);
        var r = new Row(item, leads ? 84 : small ? 49 : 65)
        {
            Margin = new Thickness(QuickGap / 2, 0, QuickGap / 2, 0),
            Padding = default,
            Role = () => Radii.Raised,
        };
        var words = CardRow.Words(name, ends, leads ? 3 : small ? 0 : 2);
        words.Margin = new Thickness(12, 0, 4, 0);
        CardRow.Fill(r, words);
        var plus = Theme.Glyph(G.Add, 13, Theme.P.TextFaint);
        // the digit that starts it, while Alt is held, comes in the plus's place
        var digit = DigitPlace(plusMiddle);
        plus.Margin = new Thickness(Row.CapLead, 0, digit.Margin.Right, 0);
        r.Add(new Grid { Children = { plus, digit } }, GridLength.Auto);
        (r.CapPlace, r.CapOver) = (digit, plus);
        CardRow.Outline(r);
        ButtonPress.On(r);
        r.OwnLook = on =>
        {
            r.Background = on || r.IsMouseOver ? Theme.P.PaneOver : Theme.P.Pane;
            r.BorderBrush = Line(on);
        };
        r.OwnLook(false);
        r.Tick = () =>
        {
            string now = Ends();
            if (ends.Text != now) ends.Text = now;
        };
        return r;
    }
}
