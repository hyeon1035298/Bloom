using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The foot of the chat window's side: the account the open chat runs on (its mark, its name and its plan, as a row like
/// the others), and under it what is left of that plan with when it starts again. A press opens the list of accounts.
internal sealed class AccountFoot : InvokeBorder
{
    private const double Detail = 12.5, SwapSize = 14, DotSize = 7;

    /// The plan's small tile beside a name.
    private const double BadgeHeight = 20, BadgeWords = 12, BadgePad = 7, BadgeGap = 12;

    private bool held;

    /// `kind`: whose AI it is (AiMark.KindOf). `logo`: one picked for the account. `badges`: what stands beside the name
    /// (the plan, T3). `usage`: null where no number is known. `live`: how many sessions are open.
    public AccountFoot(string? kind, string? logo, string name, IEnumerable<string> badges, SideUsage? usage, int live, Action open) : base(open)
    {
        AutomationProperties.SetName(this, name + (usage is null ? "" : ", " + usage.Words));
        Role = () => Radii.Row;
        Margin = new Thickness(SideSpace.Edge, 0, SideSpace.Edge, 0);
        Padding = new Thickness(SideSpace.Pad, 0, SideSpace.Pad, usage is null ? 0 : 14);
        TakePointer();
        TakeKeyboard();
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        Paint();

        var mark = new Grid { Children = { AiMark.Tile(kind, ChatStrip.Seat, logo, 18) } };
        if (live > 0)
        {
            var dot = LiveDot(live, DotSize);
            dot.VerticalAlignment = VerticalAlignment.Top;
            dot.HorizontalAlignment = HorizontalAlignment.Right;
            mark.Children.Add(dot);
        }
        var title = Theme.T(name, SideSpace.Words, Theme.P.Text, Theme.Semi);
        title.LineHeight = 19;
        foreach (string badge in badges)
            title.Inlines.Add(new Run("  " + badge) { FontSize = Detail, FontWeight = Theme.Regular, Foreground = Theme.P.TextDim });
        title.ToolTip = title.Text;
        var end = new StackPanel { Orientation = Orientation.Horizontal };
        var swap = Theme.Glyph(G.Sort, SwapSize, Theme.P.TextDim);
        swap.VerticalAlignment = VerticalAlignment.Center;
        end.Children.Add(swap);
        if (usage is null)
        {
            Child = new ChatStrip(mark, title, end: end);
            return;
        }

        var number = Figure.Of($"{usage.Shown:0}", 24, usage.Low ? Theme.P.Danger : Theme.P.Text, "%", Detail);
        number.Margin = new Thickness(8, 0, 0, 0);
        end.Children.Add(number);
        var about = Theme.T(usage.About, Detail, Theme.P.TextFaint);
        about.LineHeight = 18;
        var all = new StackPanel();
        all.Children.Add(new ChatStrip(mark, title, about, end));
        all.Children.Add(new GaugeBar(14) { Share = usage.Shown / 100, Fill = usage.Low ? Theme.P.Danger : null });
        all.Children.Add(Times(usage));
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

    private void Paint() => Background = held || IsMouseOver ? Theme.P.Hover : Brushes.Transparent;

    /// The dot that tells of open sessions, and how many.
    public static Ellipse LiveDot(int live, double size) => new() { Width = size, Height = size, Fill = Theme.P.Accent, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr($"열린 세션 {live}", $"{live} open sessions") };

    private static DockPanel Times(SideUsage usage)
    {
        var now = DateTime.Now;
        bool left = Settings.Current.UsageLeft;
        var line = new DockPanel { Height = 18, Margin = new Thickness(0, 8, 0, 0) };
        if (usage.Other is { } other)
        {
            var second = UsageSay.Of(other, null, left, now);
            var text = Theme.T(second.Label, Detail, Theme.P.TextDim);
            text.Inlines.Add(new Run($"  {second.Percent} %") { FontWeight = Theme.Semi, Foreground = second.NearlyGone ? Theme.P.Danger : Theme.P.Text });
            text.ToolTip = second.Tip;
            text.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(text, Dock.Right);
            line.Children.Add(text);
        }
        var reset = Theme.T(UsageSay.Of(usage.Main, null, left, now).Resets ?? "", Detail, Theme.P.TextFaint);
        if (usage.Resets is { } at) reset.ToolTip = ChatSides.ResetText(at);
        line.Children.Add(reset);
        return line;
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
