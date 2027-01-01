using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// The timer that ends first, or a paused one, over a tool's other lines: what is left of it large, what it is for, how far
/// it is along, and its steps. The same parts are filled again for every change, so a key that was pressed keeps its place
/// and the keyboard.
internal sealed class TimerStage : StackPanel
{
    private const double Side = 15, DigitSize = 22, LabelRoom = 48, GaugeHeight = 10;

    private readonly BigDigits digits = new("", DigitSize, Theme.P.Text, StyleForm.Now.Words.Figure) { VerticalAlignment = VerticalAlignment.Center, Beside = LabelRoom };
    private readonly TextBlock label, ends, share;
    private readonly GaugeBar bar = new(GaugeHeight);
    private readonly SmoothBorder pause;
    private TimerEntry? entry;

    public TimerStage(Action<TimerEntry> stop)
    {
        Visibility = Visibility.Collapsed;
        label = Theme.T("", 12, Theme.P.TextDim);
        label.Margin = new Thickness(8, 6, 8, 0); // on the line the digits stand on

        var cancel = ToolUi.Button(G.Close, Tr("취소", "Cancel"), () => Do(stop));
        pause = ToolUi.Button(PlayerGlyph.Pause, Tr("일시 정지", "Pause"), () => Do(e => Timers.SetPaused(e.Id, e.PausedLeft is null)));
        var more = ToolUi.Outlined(ToolUi.Button(G.Add, Tr("5분 더", "+5 min"), () => Do(e => Timers.Extend(e, TimeSpan.FromMinutes(5))), Theme.P.Text));
        more.Margin = new Thickness(4, 0, 0, 0);
        var steps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { cancel, pause, more } };
        DockPanel.SetDock(steps, Dock.Right);
        DockPanel.SetDock(digits, Dock.Left);
        // the outlined step ends a little past the gauge, whose end is where the glyph's own ink would be
        Children.Add(new DockPanel { Margin = new Thickness(Side, 12, 10, 0), Children = { steps, digits, label } });

        bar.Margin = new Thickness(Side, 7, Side, 0);
        Children.Add(bar);

        ends = Theme.T("", 12, Theme.P.TextFaint);
        share = Theme.T("", 12, Theme.P.TextDim, Theme.Medium, ellipsis: false);
        share.Margin = new Thickness(8, 0, 0, 0);
        Typography.SetNumeralAlignment(ends, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(share, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(share, Dock.Right);
        Children.Add(new DockPanel { Margin = new Thickness(Side, 5, Side, 10), Children = { share, ends } });
        Children.Add(RuledRows.Line(new Thickness(Side, 0, Side, 0)));
    }

    private void Do(Action<TimerEntry> step)
    {
        if (entry is { } e) step(e);
    }

    /// null: nothing runs, and it takes no room.
    public void Show(TimerEntry? e)
    {
        entry = e;
        Visibility = e is null ? Visibility.Collapsed : Visibility.Visible;
        if (e is null) return;
        bool paused = e.PausedLeft is not null;
        label.Text = e.Label;
        ends.Text = paused ? Tr("타이머", "Timer") + Tr(" (멈춤)", " (Paused)") : TimerWords.Ends(e.DueAt);
        string step = paused ? Tr("계속", "Resume") : Tr("일시 정지", "Pause");
        ((TextBlock)pause.Child).Text = (paused ? PlayerGlyph.Play : PlayerGlyph.Pause).ToString();
        pause.ToolTip = step;
        AutomationProperties.SetName(pause, step);
        Tick();
    }

    /// A second went by.
    public void Tick()
    {
        if (entry is not { } e) return;
        digits.Text = Timers.LeftText(e.Left);
        double left = TimerWords.Share(e);
        bar.Share = left;
        string percent = $"{Math.Round(left * 100)}%";
        if (share.Text != percent) share.Text = percent;
    }
}
