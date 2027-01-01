using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What the filter shows: the lines found on every page, those its words begin in first (FoundSettings), each run of lines
/// from one group under a title that says its page and the group. Among them the lines a switch that is off hides from
/// their page, which say what to switch on. What one letter finds by chance waits folded under them, and where nothing is
/// found stands what can be done next.
internal sealed partial class SettingsView
{
    private readonly record struct FoundGroup(string PageKey, string Page, string Title);

    private readonly record struct FoundLine((Row row, Action? toggle, Func<int, bool>? step, string group, string title) Line, FoundSettings.Place Place, FoundGroup Group,
        string? Note, (string text, Action click)? Button);

    /// The lines found so far in the build under way, as the pages gave them.
    private readonly List<FoundLine> found = new();

    /// The lines one letter found by chance are unfolded; the next words typed fold them again.
    private bool chanceOpen;

    /// The lines being added wait for this: said on each of them while filtering, with what opens the switch to turn on.
    private (string Words, Action Open)? needs;

    /// Where the filter is found in the name of a list whose lines the user puts in order, while they are added: they are
    /// found by it alone and stay in their order.
    private FoundSettings.Place? listPlace;

    /// The lines behind a switch that is off (`words`: which; `open`: goes to it). The open page leaves them out; the filter
    /// and the launcher's search find them. Where the feature they are of is off too (dimming), that comes first.
    private void Behind(string words, Action open, string filter, Action lines)
    {
        if (collected is null && filter.Length == 0) return;
        needs = dimming ? (FeatureOff, () => Go("features")) : (words, open);
        lines();
        needs = null;
    }

    /// A line that waits for a switch: its words, and at its end what to switch on first, with the › of a line that opens
    /// something.
    private static Row NeedsLine(string title, string? sub, string words)
    {
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        end.Children.Add(Theme.T(words, AboutSize, Theme.P.TextDim, ellipsis: false));
        var chevron = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
        chevron.Margin = new Thickness(10, 0, 0, 0);
        end.Children.Add(chevron);
        var row = Line(title, sub, end);
        row.Cursor = Cursors.Hand;
        return row;
    }

    /// The lines found, in their order, on the page; the arrows go through them as they stand there. Those found by chance
    /// come after a line of its own that unfolds them, and are counted only then.
    private void LayFound()
    {
        rows.Clear();
        var sorted = FoundSettings.Sorted(filterQuery!, found, f => (f.Place, f.Group.PageKey, f.Group.Page));
        found.Clear();
        hits.Clear(); // as listed: what was found only partly may have been left out
        foreach (var f in sorted) hits[f.Group.PageKey] = hits.GetValueOrDefault(f.Group.PageKey) + 1;
        var (first, chance) = FoundSettings.Parted(filterQuery!, sorted, f => f.Place);
        LayGroups(first);
        if (chance.Count == 0) return;
        string words = Tr($"다른 낱말 속에서 찾은 설정 {chance.Count}개", $"{chance.Count} more found inside other words");
        var fold = FoldLine(words, null, chanceOpen);
        fold.Margin = new Thickness(Side + CardPad, ChanceGap, Side + CardPad, 0); // its words in line with those on the cards
        Enlist(fold, words, () =>
        {
            chanceOpen = !chanceOpen;
            RebuildInPlace();
            if (!chanceOpen) return;
            // what came out begins under the window's edge, so its line goes up to where a part of the page starts
            UpdateLayout();
            ScrollToVerticalOffset(VerticalOffset + rows[sel].row.TranslatePoint(default, this).Y - PartTop);
        }, null);
        stack.Children.Add(fold);
        if (chanceOpen) LayGroups(chance);
        else
            foreach (var f in chance)
                if (--hits[f.Group.PageKey] == 0) hits.Remove(f.Group.PageKey);
    }

    /// From the last card to the line that unfolds what was found by chance.
    private const double ChanceGap = 14;

    /// `lines` in cards, one for each run of them from the same group.
    private void LayGroups(List<FoundLine> lines)
    {
        FoundGroup? last = null;
        StackPanel into = new();
        foreach (var f in lines)
        {
            if (f.Group != last)
            {
                stack.Children.Add(HeadLine(PlaceOf(f.Group), f.Note, f.Button, stack.Children.Count == 0 ? FirstGap : GroupGap));
                stack.Children.Add(CardOf(into = new StackPanel(), new Thickness(Side, 0, Side, 0)));
                last = f.Group;
            }
            into.Children.Add(f.Line.row);
            rows.Add(f.Line);
        }
    }

    /// Where the lines under it are: the page, and its group when that has a name of its own.
    private static FrameworkElement PlaceOf(FoundGroup group)
    {
        var page = Theme.T(group.Page, GroupSize, Theme.P.Text, Theme.Semi, ellipsis: false);
        if (group.Title.Length == 0 || group.Title == group.Page) return page;
        var into = Theme.Glyph(G.Right, 8, Theme.P.TextFaint);
        into.Margin = new Thickness(7, 1, 7, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { page, into, Theme.T(group.Title, GroupSize, Theme.P.TextDim, ellipsis: false) } };
    }

    // ── nothing found ──
    /// From the page's head to what stands there where nothing is found.
    private const double NothingTop = 96;

    /// What can be done where nothing is found. Enter does the first; Esc, which empties the search box, the second.
    private ActionItem[] NextSteps() =>
    [
        new() { Title = Tr("런처에서 찾기", "Search in Launcher"), Run = LookInLauncher },
        new()
        {
            Title = Tr("찾기 지우기", "Clear Search"),
            Keys = "Esc",
            Run = () =>
            {
                ClearFilter?.Invoke();
                FocusFilter?.Invoke();
            },
        },
    ];

    private void LayNothing() => stack.Children.Add(
        new EmptyState(new EmptyWords(G.Search, Tr("검색된 설정 없음", "No matching settings"), null, false, NextSteps()), step => step.Run()) { Margin = new Thickness(Side, NothingTop, Side, 0) });

    /// The launcher with what was typed here in its search box; one that stays open by its pin comes to the front.
    private void LookInLauncher()
    {
        bool open = host.Window.IsShowing;
        host.OpenView(Mode.Root, lastFilter);
        if (open) host.Window.Summon();
    }
}
