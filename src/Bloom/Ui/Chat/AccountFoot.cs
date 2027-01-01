using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The card at the foot of the chat window's side: the account the open chat runs on (its mark, its name and its plan), and
/// what is left of that plan with when it starts again. A press opens the list of accounts.
internal sealed class AccountFoot : InvokeBorder
{
    private const double Detail = 12, DetailLine = 17, NameText = 13, NameLine = 20, Mark = 16, SwapSize = 12, DotSize = 6, Gap = 8;

    /// The card's room inside its line, and from the list over it and the window's foot.
    private const double Pad = 10, PadAbove = 9, Above = 8;

    /// The plan's small tile beside a name.
    private const double BadgeHeight = 20, BadgeWords = 12, BadgePad = 7, BadgeGap = 12;

    private bool held;

    /// `kind`: whose AI it is (AiMark.KindOf). `logo`: one picked for the account. `badges`: what stands beside the name
    /// (the plan, T3). `usage`: null where no number is known. `live`: how many sessions are open.
    public AccountFoot(string? kind, string? logo, string name, IEnumerable<string> badges, SideUsage? usage, int live, Action open) : base(open)
    {
        AutomationProperties.SetName(this, name + (usage is null ? "" : ", " + usage.Words));
        Role = () => Radii.Block;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Margin = new Thickness(SideSpace.Edge, Above, SideSpace.Edge, ChatLayout.Edge);
        Padding = new Thickness(Pad, PadAbove, Pad, PadAbove);
        TakePointer();
        TakeKeyboard();
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        Paint();

        var all = new StackPanel();
        all.Children.Add(Head(kind, logo, name, badges, usage, live));
        if (usage is not null)
        {
            var now = DateTime.Now;
            all.Children.Add(About(usage, now));
            all.Children.Add(new GaugeBar { Share = usage.Shown / 100, Fill = usage.Level.Ink(), Margin = new Thickness(0, 3, 0, 1) });
            if (UsageSay.Of(usage.Main, null, Settings.Current.UsageLeft, now).Resets is { Length: > 0 } resets)
            {
                var when = Said(resets);
                if (usage.Resets is { } at) when.ToolTip = ChatSides.ResetText(at);
                all.Children.Add(when);
            }
        }
        Child = all;
    }

    /// The list of accounts is open.
    public bool Held
    {
        set
        {
            held = value;
            Paint();
        }
    }

    private void Paint() => Background = held || IsMouseOver ? Theme.P.PaneOver : Theme.P.Pane;

    /// The dot that tells of open sessions, and how many.
    public static Ellipse LiveDot(int live, double size) => new() { Width = size, Height = size, Fill = Theme.P.Accent, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr($"열린 세션 {live}", $"{live} open sessions") };

    /// The mark, the name with the plan after it, and at the end the share and the arrows of a list to pick from.
    private static DockPanel Head(string? kind, string? logo, string name, IEnumerable<string> badges, SideUsage? usage, int live)
    {
        var line = new DockPanel { Height = NameLine };
        var mark = new Grid { Width = Mark, Height = Mark, Margin = new Thickness(0, 0, Gap, 0), VerticalAlignment = VerticalAlignment.Center };
        mark.Children.Add(UsageLogo.Of(logo, Mark) ?? AiMark.Of(kind, Mark));
        if (live > 0)
        {
            var dot = LiveDot(live, DotSize);
            dot.VerticalAlignment = VerticalAlignment.Top;
            dot.HorizontalAlignment = HorizontalAlignment.Right;
            dot.Margin = new Thickness(0, -2, -2, 0);
            mark.Children.Add(dot);
        }
        line.Children.Add(mark);
        var swap = Theme.Glyph(G.Sort, SwapSize, Theme.P.TextFaint);
        swap.Margin = new Thickness(Gap, 0, 0, 0);
        DockPanel.SetDock(swap, Dock.Right);
        line.Children.Add(swap);
        if (usage is not null)
        {
            var share = Theme.T($"{usage.Shown:0}%", NameText, usage.Level.Ink() ?? Theme.P.Text, Theme.Medium, false);
            Typography.SetNumeralAlignment(share, FontNumeralAlignment.Tabular);
            share.Margin = new Thickness(Gap, 0, 0, 0);
            DockPanel.SetDock(share, Dock.Right);
            line.Children.Add(share);
        }
        var title = Theme.T(name, NameText, Theme.P.Text, Theme.Medium);
        foreach (string badge in badges)
            title.Inlines.Add(new Run("  " + badge) { FontSize = Detail, FontWeight = Theme.Regular, Foreground = Theme.P.TextDim });
        title.ToolTip = string.Concat(title.Inlines.OfType<Run>().Select(r => r.Text));
        line.Children.Add(title);
        return line;
    }

    /// What the share is of, and the account's other limit at the end.
    private static DockPanel About(SideUsage usage, DateTime now)
    {
        var line = new DockPanel();
        if (usage.Other is { } other)
        {
            var second = UsageSay.Of(other, null, Settings.Current.UsageLeft, now);
            var text = Theme.T(second.Label, Detail, Theme.P.TextDim, Theme.Regular, false);
            text.Inlines.Add(new Run($" {second.Percent}%") { FontWeight = Theme.Medium, Foreground = second.Level.Ink() ?? Theme.P.Text });
            text.LineHeight = DetailLine;
            text.ToolTip = second.Tip;
            text.Margin = new Thickness(Gap, 0, 0, 0);
            DockPanel.SetDock(text, Dock.Right);
            line.Children.Add(text);
        }
        line.Children.Add(Said(usage.About));
        return line;
    }

    private static TextBlock Said(string words)
    {
        var said = Theme.T(words, Detail, Theme.P.TextFaint);
        said.LineHeight = DetailLine;
        return said;
    }

    /// A word on a small tile beside an account's name.
    public static SmoothBorder Badge(string word) => new()
    {
        Height = BadgeHeight,
        Role = () => Radii.Control(BadgeHeight),
        Background = Theme.P.Tile,
        Padding = new Thickness(BadgePad, 0, BadgePad, 0),
        Margin = new Thickness(BadgeGap, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Theme.Label(word, BadgeWords, Theme.P.TextDim, inBorder: true),
    };
}
