using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// What an account of the home's AI usage is drawn of, whatever place it stands in (UsageRow, UsageCell, UsageAlone): what
/// UsageSays says of it, each piece in the one look it has on the home. `counted`: what the block's head says of all the
/// figures, which an account that counts something else says itself; null: the head says nothing. `openAccounts`: where one
/// that is signed out is signed in again.
internal sealed class UsageFace(UsageSays says, UsageShape shape, string? counted, Action? openAccounts)
{
    /// The mark at the start of the account's line, from there to its name, and between two pieces of a line.
    public const double MarkSize = 16, NameFrom = 24, Between = 12;

    /// How high a line of small words is under another, and a chip.
    public const double LineHigh = 17;
    private const double NameSize = 14, ChipHigh = 18, ChipSize = 11.5, ChipSide = 7, ChipGap = 8;

    /// Before a figure's unit, before a percent in small words, and before those of a limit nearly used up.
    private const double UnitGap = 3, PercentGap = 4, WarningSize = 11, WarningGap = 4;

    /// A figure so large stands out to the left by this part of its size, on the edge of the small words over it.
    private const double Large = 26, StandsOut = 0.05;

    /// What is left of the ink of old numbers.
    private const double OldInk = 0.55;

    public UsageSays Says => says;

    public UsageShape Shape => shape;

    private double Ink => says.Stale ? OldInk : 1;

    private static double WordSize => Row.HomeRest;

    // ── the account ─────────────────────────────────────────────────────────────────────────────

    public FrameworkElement Mark() => UsageParts.Mark(says, MarkSize);

    /// Its name, after it the page shown of several, and with `more` its plan and whose account it is: as many of them as the
    /// line has room for.
    public InLine Name(bool more = true)
    {
        var name = Theme.T(says.Title, NameSize, Theme.P.Text, Theme.Semi);
        var pages = says.Pages.Count > 1 ? Pager() : null;
        if (!more) return new InLine(ChipGap, name, pages);
        return new InLine(ChipGap, name, pages, says.Plan is { } plan ? Chip(plan) : null, says is { Who: { } who, Page.Group: null } ? Said(who) : null);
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
        var end = Figure.Of(value, size, main is { NearlyGone: true } ? Theme.P.Danger : Theme.P.Text, unit.Length > 0 ? unit : null, WordSize, UnitGap);
        end.Opacity = Ink;
        return end;
    }

    /// How far to the left of its place a figure so large stands.
    public static double Out(double size) => size >= Large ? size * StandsOut : 0;

    /// The share of the figure as the shape draws it on a line of its own; null for one that has none, and for an account
    /// with no numbers.
    public Gauge? Bar()
    {
        if (says.Page?.Main is not { } main) return null;
        return shape == UsageShape.Gauge ? Filled(new GaugeBar(), main) : null;
    }

    /// The share on the edge of the account's card, whose corners are `corner`.
    public Gauge Edge(Func<CornerRadius> corner)
    {
        var edge = new EdgeGauge(corner);
        return says.Page?.Main is { } main ? Filled(edge, main) : edge;
    }

    private Gauge Filled(Gauge bar, UsageSay main)
    {
        (bar.Share, bar.Fill, bar.Opacity) = (main.Share, main.NearlyGone ? Theme.P.Danger : null, Ink);
        return bar;
    }

    // ── small words ─────────────────────────────────────────────────────────────────────────────

    /// What the figure counts, where nothing else says so, and how old the numbers are where they are old.
    private List<(string Words, string? Tip)> About()
    {
        var about = new List<(string, string?)>();
        if (says.Age is { } age) about.Add((age, says.AgeTip));
        if (says.Page is { } page && page.Counted != counted) about.Add((page.Counted, null));
        return about;
    }

    /// The same as a line of its own; null: there is nothing to say.
    public FrameworkElement? AboutLine() => About() is { Count: > 0 } about ? new InLine(Between, [.. about.Select(a => Said(a.Words, a.Tip))]) : null;

    /// What the figure is, where nothing else says so: AboutLine's words, or whether an amount is left or used; null: there is
    /// nothing to say, or no room for it.
    public FrameworkElement? Reads(double room)
    {
        if (says.Balance is not null) return Reset(room);
        var about = About();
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
        if ((says.SignedOut is not null ? UsageParts.OutWords : says.Balance?.Label) is { } instead) return Wide(instead) <= room ? Said(instead) : new InLine(0);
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

    /// A limit's name and its percent; nearly used up it is red, with a mark for those who do not tell it by the colour.
    private FrameworkElement Said(UsageSay limit)
    {
        var words = Said(limit.Short + " ");
        words.Inlines.Add(new Run(limit.Percent + "%") { Foreground = limit.NearlyGone ? Theme.P.Danger : Theme.P.Text });
        if (!limit.NearlyGone) return words;
        words.Foreground = Theme.P.Danger;
        return new InLine(WarningGap, Theme.Glyph(G.Warning, WarningSize, Theme.P.Danger), words);
    }
}
