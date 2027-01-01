using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The periods of a token block at its head: the usual ones each on a button with a last one for the rest, or in a narrow
/// place the one chosen with the others under it.
internal static class TokenPeriods
{
    /// What a head holds beside them: the room after its title and before its note, and its refresh sign.
    private const double AfterTitle = 12, BeforeNote = 18, Refresh = 20;

    /// The size of the title of a block's head, and what the widths of its words may differ by on a screen.
    private const double TitleSize = 14, Give = 4;

    /// Gives block `s`, which shows `view`, the choice. `pick`: takes another period; `open`: shows all of them under an
    /// element. To be called once the block knows how it is laid out: its head is made after what it shows, for the same place.
    public static void On(Section s, TokenView view, Action<TokenPeriod> pick, Action<FrameworkElement> open)
    {
        double wide = 0;
        if (s.Lay is { } lay)
            s.Lay = at =>
            {
                wide = at.Inner;
                return lay(at);
            };
        s.Choice = () =>
        {
            var menu = TokenViews.Period(view, open);
            double free = wide - TextWidth.Of(s.Title ?? "", TitleSize, Theme.Semi) - AfterTitle - Give;
            if (s.Note is { } note) free -= BeforeNote + TextWidth.Of(note, Row.HomeRest, Theme.Regular);
            if (s.Reload is not null) free -= Refresh;
            if (TokenPeriodButtons.WideOf(view.Period) > free) return menu;
            var buttons = new TokenPeriodButtons(view.Period, "period " + s.HomeKey, pick, open);
            var all = new HeadChoice(() => open(buttons.More)) { Child = buttons, ToolTip = menu.ToolTip };
            AutomationProperties.SetName(all, AutomationProperties.GetName(menu));
            return all;
        };
    }
}

/// The buttons of TokenPeriods. The ground of the one chosen goes from the last one to it, its front end first.
internal sealed class TokenPeriodButtons : Panel
{
    private const double High = 28, Side = 10, Between = 8, WordSize = 13, SignSize = 9, SignGap = 6;

    /// How long the end of the ground that goes ahead takes, and the one that follows, in milliseconds.
    private const double AheadMs = 160, BehindMs = 220;

    private static readonly TokenPeriod[] Usual = [TokenPeriod.Month, TokenPeriod.Week, TokenPeriod.Day];

    private readonly double[] wide;
    private double[] ends = [0, 0];

    /// The button that shows all the periods.
    public InvokeBorder More { get; }

    public TokenPeriodButtons(TokenPeriod now, string key, Action<TokenPeriod> pick, Action<FrameworkElement> open)
    {
        wide = Widths(now);
        foreach (var p in Usual)
            Add(new InvokeBorder(() =>
            {
                if (p != now) pick(p);
            }), TokenViews.Covers(p), Word(TokenViews.Short(p), p == now), p == now);
        bool other = !Usual.Contains(now);
        var sign = Theme.Glyph(G.Down, SignSize, other ? Ink(true) : Theme.P.TextFaint);
        var shows = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (other)
        {
            shows.Children.Add(Word(TokenViews.Short(now), true));
            sign.Margin = new Thickness(SignGap, 1, 0, 0);
        }
        shows.Children.Add(sign);
        InvokeBorder more = null!;
        More = more = Add(new InvokeBorder(() => open(more)), other ? $"{TokenViews.PeriodWord}, {TokenViews.Covers(now)}" : TokenViews.PeriodWord, shows, other);

        int at = other ? Usual.Length : Array.IndexOf(Usual, now);
        double left = wide.Take(at).Sum() + at * Between;
        double[] rest = [left, left + wide[at]];
        _ = new TokenMotion<double[]>(this, key, rest, last => Way(last, rest), to =>
        {
            ends = to;
            InvalidateVisual();
        });
    }

    /// How much room they take with `now` chosen.
    public static double WideOf(TokenPeriod now) => Widths(now) is var all ? all.Sum() + (all.Length - 1) * Between : 0;

    private static double[] Widths(TokenPeriod now)
    {
        static double Of(TokenPeriod p) => Math.Ceiling(TextWidth.Of(TokenViews.Short(p), WordSize, Theme.Regular));
        return [.. Usual.Select(p => Of(p) + 2 * Side), Usual.Contains(now) ? High : Of(now) + SignGap + SignSize + 2 * Side];
    }

    private static (double, Func<double, double[]>)? Way(double[] last, double[] rest)
    {
        if (last.Zip(rest).All(e => Math.Abs(e.First - e.Second) < 0.5)) return null;
        bool right = rest[0] > last[0];
        return (BehindMs, t =>
        {
            double ahead = TokenCurve.Glide(t * BehindMs / AheadMs), behind = TokenCurve.Glide(t);
            return [last[0] + (rest[0] - last[0]) * (right ? behind : ahead), last[1] + (rest[1] - last[1]) * (right ? ahead : behind)];
        }
        );
    }

    private static Brush Ink(bool on) => !on ? Theme.P.TextDim : Theme.P.ContrastTheme ? Theme.P.MainInk : Theme.P.Text;

    private static TextBlock Word(string words, bool on)
    {
        var word = Theme.Label(words, WordSize, Ink(on), Theme.Medium, inBorder: true);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        return word;
    }

    private InvokeBorder Add(InvokeBorder button, string name, FrameworkElement shows, bool on)
    {
        (button.Height, button.CornerRadius, button.Child, button.ToolTip) = (High, Radii.Control(High), shows, name);
        (button.BorderBrush, button.BorderThickness) = (Theme.P.Line, new Thickness(1));
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        AutomationProperties.SetName(button, name);
        if (on) AutomationProperties.SetItemStatus(button, Tr("선택됨", "Selected"));
        Children.Add(button);
        return button;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        for (int i = 0; i < wide.Length; i++) InternalChildren[i].Measure(new Size(wide[i], High));
        return new Size(wide.Sum() + (wide.Length - 1) * Between, High);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0;
        for (int i = 0; i < wide.Length; i++)
        {
            InternalChildren[i].Arrange(new Rect(x, 0, wide[i], High));
            x += wide[i] + Between;
        }
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawGeometry(Theme.P.ContrastTheme ? Theme.P.Main : Theme.P.Selected, null, SmoothBorder.Shape(new Rect(ends[0], 0, Math.Max(0, ends[1] - ends[0]), High), Radii.Control(High)));
    }
}
