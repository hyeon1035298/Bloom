using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The timer view and the calendar share one countdown. Only the digits and the ruler change each second.
internal static class TimerCards
{
    public const double QuickGap = 8;
    private const double StageHeight = 132, SmallHeight = 112, DayHeight = 104, Ruler = 10;

    public static Row Stage(ResultItem item, TimerEntry e, ActionItem pause, bool small, Action<string> pick)
    {
        string length = Tr($"{Timers.DurationText(TimerWords.Length(e))} 타이머", $"{Timers.DurationText(TimerWords.Length(e))} timer");
        var name = Theme.T(e.Label, TextSize.Title, Theme.P.Text, Theme.Semi);
        var note = Caption(length == e.Label ? null : length, e.PausedLeft is null ? TimerWords.Ends(e.DueAt) : null);
        FrameworkElement words = note is null ? name : CardRow.Words(name, note, 2);
        words.Margin = new Thickness(20, 0, 12, 0);
        var more = ActionButton.Primary(item.PrimaryLabel, Keys.Enter, () => item.Run?.Invoke(), compact: small);
        void Chosen(bool on)
        {
            // The key is the stage's only while it is chosen.
            if (more.Child is StackPanel { Children: [FrameworkElement cap, ..] })
                cap.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        SmoothBorder Step(string label, Action run) => small ? ActionButton.Make(label, false, run) : ActionButton.Quiet(label, null, run);
        var cancel = Step(Tr("취소", "Cancel"), () => Timers.Remove(e.Id));
        var buttons = ActionButton.Line(cancel, Step(pause.Title, pause.Run), more);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(buttons, Dock.Right);
        var face = new DockPanel();
        face.Children.Add(buttons);
        return Countdown(item, e, pick, small ? SmallHeight : StageHeight, small ? TextSize.FigureSmall : TextSize.Figure,
            face, words, Chosen);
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
        var lines = new DockPanel();
        lines.Children.Add(bar);
        lines.Children.Add(face);
        double side = height == DayHeight ? 16 : 20;
        var card = new Border { Background = Brushes.Transparent, Padding = new Thickness(side, 16, side, 16), Child = lines };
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
        CardRow.Dress(row, chosen, [words]);
        if (e.PausedLeft is null) row.Tick = () =>
        {
            digits.Text = Timers.LeftText(e.Left);
            bar.Share = TimerWords.Share(e);
        };
        return row;
    }

    /// Quick Start shows when the timer would end if started now.
    public static Row Quick(ResultItem item, TimeSpan length, bool leads)
    {
        string Ends() => TimerWords.Ends(Timers.After(length));
        var name = Theme.T(Timers.DurationText(length), leads ? 28 : 20, Theme.P.Text, StyleForm.Now.Words.Figure);
        var ends = Theme.T(Ends(), TextSize.Small, Theme.P.TextFaint);
        Typography.SetNumeralAlignment(ends, FontNumeralAlignment.Tabular);
        var r = new Row(item, leads ? 96 : 68) { Margin = CardRow.Margins(QuickGap), Padding = default };
        var words = CardRow.Words(name, ends, leads ? 4 : 1);
        words.Margin = new Thickness(16, 0, 12, 0);
        CardRow.Fill(r, words);
        CardRow.Dress(r);
        r.Tick = () =>
        {
            string now = Ends();
            if (ends.Text != now) ends.Text = now;
        };
        return r;
    }
}
