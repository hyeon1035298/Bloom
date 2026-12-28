using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// One AI on the new chat's page: its mark, name and plan, and what is left of the plan in a large figure with a bar
/// and when it starts again. One Bloom knows no number for says the model it would answer with instead. A press puts the
/// chat on that AI.
internal sealed class AiCard : PageCard
{
    private const double Mark = 15, MarkGap = 10, NameText = 17, Tick = 14, HeadHeight = 22;
    private const double Number = 38, Percent = 17, Words = 13, When = 12.5, NumberAbove = 9, BarAbove = 6, BarHeight = 10;

    /// What puts the reset time, at the line's other end, on the figure's baseline.
    private const double WhenRise = 5;

    public AiCard(ChatChoice choice, string model, Action pick) : base(choice.Name, choice.Chosen, pick)
    {
        ToolTip = choice.Name + "\n" + model;
        Padding = new Thickness(16, 13, 16, 16);
        var all = new StackPanel();
        all.Children.Add(Head(choice));
        if (choice.Usage is { } usage) Left(all, usage);
        else
        {
            var says = Theme.T(model, Words, Theme.P.TextDim);
            says.Margin = new Thickness(Mark + MarkGap, NumberAbove, 0, 0);
            all.Children.Add(says);
        }
        Child = all;
        if (choice.Chosen) SelectedTone.Set(all, true);
    }

    private static DockPanel Head(ChatChoice choice)
    {
        var line = new DockPanel { Height = HeadHeight, LastChildFill = false };
        var mark = AiMark.Of(choice.Kind, Mark);
        mark.Margin = new Thickness(0, 0, MarkGap, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(mark);
        if (choice.Chosen)
        {
            var tick = Theme.Glyph(G.Check, Tick, Theme.P.Text);
            DockPanel.SetDock(tick, Dock.Right);
            line.Children.Add(tick);
        }
        line.Children.Add(Theme.T(choice.Name, NameText, Theme.P.Text, Theme.Semi));
        if (choice.Usage?.Plan is { Length: > 0 } plan) line.Children.Add(AccountFoot.Badge(plan));
        return line;
    }

    private static void Left(StackPanel into, SideUsage usage)
    {
        var line = new Grid { Margin = new Thickness(0, NumberAbove, 0, 0) };
        var figure = Figure.Of($"{usage.Shown:0}", Number, usage.Low ? Theme.P.Danger : Theme.P.Text, "%", Percent);
        if (figure.Inlines.LastInline is Run unit) unit.Foreground = figure.Foreground;
        figure.Inlines.Add(new Run("  ") { FontSize = Words });
        figure.Inlines.Add(new Run(usage.About) { FontSize = Words, Foreground = Theme.P.TextDim });
        figure.HorizontalAlignment = HorizontalAlignment.Left;
        line.Children.Add(figure);
        if (usage.Resets is { } at)
        {
            var when = Theme.T(TimerWords.Away(at - DateTime.Now), When, Theme.P.TextFaint, Theme.Regular, false);
            when.HorizontalAlignment = HorizontalAlignment.Right;
            when.VerticalAlignment = VerticalAlignment.Bottom;
            when.Margin = new Thickness(0, 0, 0, WhenRise);
            when.ToolTip = ChatSides.ResetText(at);
            line.Children.Add(when);
        }
        into.Children.Add(line);
        into.Children.Add(new GaugeBar(BarHeight) { Share = usage.Shown / 100, Fill = usage.Low ? Theme.P.Danger : null, Margin = new Thickness(0, BarAbove, 0, 0) });
    }
}
