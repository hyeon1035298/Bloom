using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What an account of the home's AI usage is drawn of, whatever place it stands in (UsageRail, UsageCell, UsageSmall,
/// UsageLines, UsageAlone): what UsageSays says of it, each piece in the one look it has on the home. `counted`: what the
/// block's head says of all the figures, which an account that counts something else says itself; null: the head says
/// nothing. `openAccounts`: where one that is signed out is signed in again. `hand`: what takes hold of it; null: a picture.
internal sealed class UsageFace(UsageSays says, UsageLook look, string? counted, Action? openAccounts, UsageHand? hand = null)
{
    /// Marks the line that starts with its name (Tag).
    public static readonly object NameTag = new();

    /// The mark at the start of the account's line, from there to its name, and between two pieces of a line.
    public const double MarkSize = 16, NameFrom = 24, Between = 12;

    /// The name beside a rail's figure, and the least room for the whole way back in.
    private const double RailNameSize = 13, WayBackLeast = 110;
    public const double RailWordSize = 12;

    /// How high a line of small words is under another, and a chip.
    public const double LineHigh = 17;

    /// The box of a gauge that is one of many, whatever is drawn in it.
    public const double MeterHigh = 8;
    private const double NameSize = 14, ChipHigh = 18, ChipSize = 11.5, ChipSide = 7, ChipGap = 8;

    /// Before a figure's unit, before a percent in small words, and before those of a limit nearly used up.
    private const double UnitGap = 3, PercentGap = 4, WarningSize = 11, WarningGap = 4;

    /// A figure so large stands out to the left by this part of its size, on the edge of the small words over it.
    private const double Large = 26, StandsOut = 0.05;

    /// What is left of the ink of old numbers.
    private const double OldInk = 0.55;

    public UsageSays Says => says;

    public UsageHand? Hand => hand;

    public UsageShape Shape => look.Shape;

    /// Each of its limits has a gauge of its own, where there is room for them.
    public bool Every => look is { Every: true, Shape: UsageShape.Gauge };

    private double Ink => says.Stale ? OldInk : 1;

    private static double WordSize => Row.HomeRest;

    // ── the account ─────────────────────────────────────────────────────────────────────────────

    public FrameworkElement Mark() => UsageParts.Mark(says, MarkSize);

    /// Its name, after it the page shown of several, and with `more` its plan and whose account it is: as many of them as the
    /// line has room for.
    public InLine Name(bool more = true) => Named(Theme.T(says.Title, NameSize, Theme.P.Text, Theme.Semi), more);

    /// The name comes first: a pager that would shorten it is left out, and a plan that does not fit joins the small words below.
    public InLine RailName(double room, out string? below)
    {
        var title = Theme.Label(says.Title, RailNameSize, Theme.P.Text, Theme.Medium, ellipsis: true);
        var pages = says.Pages.Count > 1 ? Pager() : null;
        if (pages is not null && WidthOf(title) + ChipGap + WidthOf(pages) > room) pages = null;
        var plan = says.Plan is { } text ? Chip(text) : null;
        below = null;
        if (plan is not null && WidthOf(title) + (pages is null ? 0 : pages.DesiredSize.Width + ChipGap) + ChipGap + WidthOf(plan) > room)
        {
            below = says.Plan;
            plan = null;
        }
        return new InLine(ChipGap, title, pages, plan) { Tag = NameTag };
    }

    private InLine Named(TextBlock name, bool more)
    {
        var pages = says.Pages.Count > 1 ? Pager() : null;
        if (!more) return new InLine(ChipGap, name, pages) { Tag = NameTag };
        return new InLine(ChipGap, name, pages, says.Plan is { } plan ? Chip(plan) : null, says is { Who: { } who, Page.Group: null } ? Said(who) : null) { Tag = NameTag };
    }

    public double NameWide => TextWidth.Of(says.Title, NameSize, Theme.Semi);

    /// What tells it from another in small words under its name.
    public FrameworkElement? Told() => (says.Who ?? says.Plan) is { } told ? Said(told) : null;

    /// The page shown of several, which a click anywhere on the account turns.
    private SmoothBorder Pager()
    {
        var chip = Chip($"{says.At + 1}/{says.Pages.Count}");
        chip.ToolTip = Tr("클릭하여 그룹 전환", "Click to switch model group");
        return chip;
    }

    private static SmoothBorder Chip(string words)
    {
        var text = Theme.Label(words, ChipSize, Theme.P.TextDim, inBorder: true);
        Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        return new SmoothBorder { Height = ChipHigh, CornerRadius = Radii.Control(ChipHigh), Background = Theme.P.Key, Padding = new Thickness(ChipSide, 0, ChipSide, 0), VerticalAlignment = VerticalAlignment.Center, Child = text };
    }

    // ── how much there is ───────────────────────────────────────────────────────────────────────

    /// What stands for its numbers, no wider than `room`: the large figure, an API key's balance, or the way back in where it is
    /// signed out (`small`: as a sign alone).
    public FrameworkElement End(double size, double room, bool small = false)
    {
        if (says.SignedOut is { } account) return UsageParts.SignInAgain(account, openAccounts, small);
        var main = says.Page?.Main;
        var (value, unit) = main is null ? (says.Balance?.Amount ?? "", "") : (main.Percent, "%");
        double wide = Figure.Wide(value, size, unit, WordSize, UnitGap);
        if (wide > room && room > 0) size = Math.Floor(size * room / wide);
        var end = Figure.Of(value, size, main?.Level.Ink() ?? Theme.P.Text, unit.Length > 0 ? unit : null, WordSize, UnitGap);
        end.Opacity = Ink;
        return end;
    }

    /// The percent sign belongs to the reading, at the same size and weight as its tabular digits.
    public FrameworkElement RailValue(double size, double room)
    {
        if (says.SignedOut is not null)
        {
            var back = End(0, room, small: room < WayBackLeast);
            back.ToolTip ??= UsageParts.OutWords;
            return back;
        }
        var main = says.Page?.Main;
        string value = main is null ? says.Balance?.Amount ?? "" : main.Percent + "%";
        var figure = Theme.Label(value, size, main?.Level.Ink() ?? Theme.P.Text, Theme.Medium);
        Typography.SetNumeralAlignment(figure, FontNumeralAlignment.Tabular);
        figure.Opacity = Ink;
        return WidthOf(figure) > room ? Figure.Fitted(figure) : figure;
    }

    private static double WidthOf(FrameworkElement part)
    {
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(part.DesiredSize.Width);
    }

    /// Keep a label and its percentage together. Lower priorities give way first on a short card;
    /// the account tooltip still has every limit, reset, plan and identity.
    public List<(FrameworkElement Part, int Priority)> RailNotes(double room, string? plan)
    {
        const int Meaning = 7, Warning = 5, Age = 4, ResetAt = 3, Limit = 2, Extra = 1;
        List<(FrameworkElement Part, int Priority)> notes = [];
        TextBlock Words(string text, Brush? ink = null, string? tip = null)
        {
            var label = Theme.Label(text, RailWordSize, ink ?? Theme.P.TextFaint);
            Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
            (label.Opacity, label.ToolTip) = (Ink, tip);
            return label;
        }

        void Add(string text, int priority, string? tip = null, string? shorter = null)
        {
            var label = Words(text, tip: tip);
            if (WidthOf(label) > room && shorter is not null) label = Words(shorter, tip: text);
            if (WidthOf(label) > room)
            {
                if (priority == Meaning)
                {
                    notes.Add((Figure.Fitted(label), priority));
                    return;
                }
                label.ToolTip ??= text;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.MaxWidth = room;
            }
            notes.Add((label, priority));
        }

        if (says.Balance is { } balance) Add(balance.Label, Meaning);
        if (says.Age is { } age) Add(age, Age, says.AgeTip);
        if (says.Page is { } page && page.Counted != counted) Add(page.Counted, Meaning);
        if (says.Page?.Main is { Resets: { } reset } main) Add(reset, ResetAt, shorter: main.Until);
        var tightest = says.Page?.Tightest;
        foreach (var limit in Others(2))
        {
            bool warning = limit.NearlyGone;
            var ink = limit.Level.Ink();
            FrameworkElement words = Words($"{limit.Short} {limit.Percent}%", ink);
            double space = Math.Floor(room) - (warning ? WarningSize + WarningGap : 0);
            if (WidthOf(words) > space)
            {
                // A model name may be arbitrarily long. Shorten only the name, not the percentage.
                var percent = Words(limit.Percent + "%", ink, limit.Tip);
                double left = space - WidthOf(percent) - PercentGap - 2; // leave room for display-mode rounding
                if (left >= RailWordSize * 2)
                {
                    var label = Words(limit.Short, ink, limit.Tip);
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                    label.MaxWidth = left;
                    words = new InLine(PercentGap, label, percent);
                }
                else if (warning) words = percent;
                else continue;
            }
            if (!warning) notes.Add((words, Limit));
            else
            {
                var sign = Theme.Glyph(G.Warning, WarningSize, Theme.P.Danger);
                sign.ToolTip = limit.Tip;
                notes.Add((WidthOf(words) <= space ? new InLine(WarningGap, sign, words) : sign, ReferenceEquals(limit, tightest) ? Warning + 1 : Warning));
            }
        }
        if (says is { Who: { } who, Page.Group: null }) Add(who, Extra);
        if (plan is not null) Add(plan, Extra);
        return notes;
    }

    /// How far to the left of its place a figure so large stands.
    public static double Out(double size) => size >= Large ? size * StandsOut : 0;

    /// The share of the figure as the shape draws it on a line of its own; null for one that has none, and for an account
    /// with no numbers.
    public Gauge? Bar(bool full = false)
    {
        if (says.Page?.Main is not { } main || Shape != UsageShape.Gauge) return null;
        return Lit(UiStyle.Liquid ? new GaugeBar(thick: full ? 8 : 5) : new GaugeBar(), main);
    }

    /// `bar` as far as `limit` goes; in Liquid Glass its colour tells how much is left, too.
    private Gauge Lit(GaugeBar bar, UsageSay limit)
    {
        Filled(bar, limit);
        if (UiStyle.Liquid) bar.Fill = LiquidLight.Reading(limit);
        return bar;
    }

    /// The share on the edge of the account's card, whose corners are `corner`.
    public Gauge Edge(Func<CornerRadius> corner)
    {
        var edge = new EdgeGauge(corner);
        return says.Page?.Main is { } main ? Filled(edge, main) : edge;
    }

    private Gauge Filled(Gauge bar, UsageSay main)
    {
        (bar.Share, bar.Fill, bar.Opacity) = (main.Share, main.Level.Ink(), Ink);
        return bar;
    }

    // ── one limit of many (UsageMeters) ─────────────────────────────────────────────────────────

    /// What all the figures tell where each has its limit's name.
    public static string Tells => Settings.Current.UsageLeft ? Tr("남은 만큼", "Remaining") : Tr("쓴 만큼", "Used");

    /// The same as a line of its own, with how old the numbers are where they are old.
    public FrameworkElement TellsLine() => new InLine(Between, says.Age is { } age ? Said(age, says.AgeTip) : null, Said(Tells));

    /// The unit of a figure that is one of many, and the room before it.
    private const double SmallUnit = 11, SmallUnitGap = 2;

    public Gauge Meter(UsageSay limit) => Lit(UiStyle.Liquid ? new GaugeBar(MeterHigh, 5) : new GaugeBar(MeterHigh), limit);

    public TextBlock Reading(UsageSay limit, double size)
    {
        var figure = Figure.Of(limit.Percent, size, limit.Level.Ink() ?? Theme.P.Text, "%", SmallUnit, SmallUnitGap);
        figure.Opacity = Ink;
        return figure;
    }

    /// The widest such a figure gets.
    public static double ReadingMost(double size) => Figure.Wide("100", size, "%", SmallUnit, SmallUnitGap);

    /// Its name, cut where it is a model's long one.
    public TextBlock Called(UsageSay limit)
    {
        var name = Small(limit.Short, limit.NearlyGone);
        (name.TextTrimming, name.ToolTip) = (TextTrimming.CharacterEllipsis, limit.Tip);
        return name;
    }

    public static double CalledWide(UsageSay limit) => SmallWide(limit.Short);

    /// How wide small words among the limits are (Small).
    public static double SmallWide(string words) => Math.Ceiling(TextWidth.Of(words, RailWordSize, Theme.Regular));

    /// Small words among the limits.
    public TextBlock Small(string words, bool warning = false)
    {
        var small = Theme.Label(words, RailWordSize, warning ? Theme.P.Danger : Theme.P.TextFaint);
        Typography.SetNumeralAlignment(small, FontNumeralAlignment.Tabular);
        small.Opacity = Ink;
        return small;
    }

    /// Up to `most` limits of its page in their order: the main one always, and one that is nearly used up before another.
    public List<UsageSay> Shown(int most)
    {
        if (says.Page is not { } page) return [];
        var others = Others(most - 1);
        return [.. page.Limits.Where(l => ReferenceEquals(l, page.Main) || others.Contains(l))];
    }

    /// Its name alone does not say whose it is, or its numbers are old ones.
    public bool Unclear => (says.Age ?? Whose) is not null;

    private string? Whose => says.Page?.Group is null ? says.Who : null;

    /// The line under its name, `room` wide at the name: how old its numbers are, else whose it is or a plan that has no room
    /// after the name; null: there is nothing to say.
    public FrameworkElement? UnderName(double room)
    {
        string? words = says.Age ?? Whose;
        if (words is null) RailName(room, out words);
        if (words is null) return null;
        var under = Small(words);
        (under.TextTrimming, under.ToolTip) = (TextTrimming.CharacterEllipsis, says.Age is null ? null : says.AgeTip);
        return under;
    }

    /// What an account without limits says in small words: whether its amount is left or used, or that it is signed out; null:
    /// there is nothing to say, or no room.
    public FrameworkElement? Instead(double room) => InsteadWords is { } words && SmallWide(words) <= room ? Small(words) : null;

    private string? InsteadWords => says.SignedOut is not null ? UsageParts.OutWords : says.Balance?.Label;

    // ── small words ─────────────────────────────────────────────────────────────────────────────

    /// What the figure counts, where nothing else says so, and how old the numbers are where they are old.
    private List<(string Words, string? Tip)> About(bool figure = true)
    {
        var about = new List<(string, string?)>();
        if (says.Age is { } age) about.Add((age, says.AgeTip));
        if (figure && says.Page is { } page && page.Counted != counted) about.Add((page.Counted, null));
        return about;
    }

    /// The same as a line of its own; null: there is nothing to say.
    public FrameworkElement? AboutLine() => About() is { Count: > 0 } about ? new InLine(Between, [.. about.Select(a => Said(a.Words, a.Tip))]) : null;

    /// What the figure is, where nothing else says so: AboutLine's words, or whether an amount is left or used; null: there is
    /// nothing to say, or no room for it. Without `figure` what it is has been said, and only its age is left to say.
    public FrameworkElement? Reads(double room, bool figure = true)
    {
        if (says.Balance is not null) return figure ? Reset(room) : null;
        var about = About(figure);
        while (about.Count > 0 && about.Sum(a => Wide(a.Words) + Between) - Between > room) about.RemoveAt(about.Count - 1);
        return about.Count > 0 ? new InLine(Between, [.. about.Select(a => Said(a.Words, a.Tip))]) : null;
    }

    /// When the figure's limit fills up again, in the longest words `room` has, or what an API key's amount is (left or used);
    /// null: that is not known, or has no room.
    public FrameworkElement? Reset(double room) => says.Balance is { } balance ? (Wide(balance.Label) <= room ? Said(balance.Label) : null) : ResetWords(room) is { } words ? Said(words) : null;

    private string? ResetWords(double room) =>
        says.Page?.Main is not { Until: { } until, Resets: { } whole } ? null : Wide(whole) <= room ? whole : Wide(until) <= room ? until : null;

    /// The other limits, one that is nearly used up before those that are not, `most` of them at the most.
    private List<UsageSay> Others(int most) =>
        says.Page is not { } page ? [] : [.. page.Others.OrderByDescending(o => o.NearlyGone).Take(most).OrderBy(o => page.Limits.TakeWhile(l => !ReferenceEquals(l, o)).Count())];

    /// The other limit in place `at`, where the account has so many and `room` holds it.
    public FrameworkElement? Other(int at, double room) => Others(2) is var others && at < others.Count && Wide(others[at]) <= room ? Said(others[at]) : null;

    /// On a short card keep at least the warning when the limit would be cut.
    public FrameworkElement? Tightest(double room)
    {
        if (says.Page?.Tightest is not { } limit) return null;
        if (Wide(limit) <= room) return Said(limit);
        return limit.NearlyGone && room >= WarningSize ? Theme.Glyph(G.Warning, WarningSize, Theme.P.Danger) : null;
    }

    /// The line under an account, `room` wide: at the left when it fills up again, at the right the other limits, `most` at
    /// the most. Too narrow for all of it, the last of those goes first, but one nearly used up stays and the reset is said
    /// shorter or not at all. `about`: what is said of the figure goes before it.
    public FrameworkElement Foot(double room, int most, bool about = true)
    {
        // whole or not at all: the button and the card's tooltip say it too
        if (InsteadWords is { } instead) return Wide(instead) <= room ? Said(instead) : new InLine(0);
        var first = about ? About() : [];
        var others = Others(most);
        double left = room - first.Sum(f => Wide(f.Words) + Between);
        double Rest() => left - others.Sum(o => Wide(o) + Between);
        string? reset = ResetWords(left);
        double need = reset is null ? -Between : Wide(reset);
        while (Rest() < need && others.FindLastIndex(o => !o.NearlyGone) is >= 0 and var quiet) others.RemoveAt(quiet);
        if (Rest() < need) reset = ResetWords(Rest());
        if (reset is not null) first.Add((reset, null));
        var line = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        line.Children.Add(new InLine(Between, [.. first.Select(f => Said(f.Words, f.Tip))]));
        if (others.Count == 0) return line;
        var end = new InLine(Between, [.. others.Select(Said)]) { Margin = new Thickness(first.Count > 0 ? Between : 0, 0, 0, 0) };
        Grid.SetColumn(end, 1);
        line.Children.Add(end);
        return line;
    }

    private static double Wide(string words) => Math.Ceiling(TextWidth.Of(words, WordSize, Theme.Regular));

    private static double Wide(UsageSay limit) => Wide(limit.Short) + PercentGap + Wide(limit.Percent + "%") + (limit.NearlyGone ? WarningSize + WarningGap : 0);

    private TextBlock Said(string words, string? tip = null)
    {
        var said = Theme.T(words, WordSize, Theme.P.TextFaint);
        Typography.SetNumeralAlignment(said, FontNumeralAlignment.Tabular);
        (said.Opacity, said.ToolTip) = (Ink, tip);
        return said;
    }

    /// A limit's name and its percent; nearly used up both are red, with a mark for those who do not tell it by the colour.
    private FrameworkElement Said(UsageSay limit)
    {
        var words = Said(limit.Short + " ");
        words.Inlines.Add(new Run(limit.Percent + "%") { Foreground = limit.Level.Ink() ?? Theme.P.Text });
        if (!limit.NearlyGone) return words;
        words.Foreground = Theme.P.Danger;
        return new InLine(WarningGap, Theme.Glyph(G.Warning, WarningSize, Theme.P.Danger), words);
    }
}
