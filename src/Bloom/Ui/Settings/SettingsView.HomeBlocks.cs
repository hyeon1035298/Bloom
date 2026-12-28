using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 › 런처 › 홈 블록: a card with a picture of the home as it is now and the ways to change it, then every block with its
/// switch, those on the home and those that can be put in, in two columns. A block switched stays where it is until the page
/// is opened again; the counts and the picture follow. Their order and place are changed in 홈 편집.
internal sealed partial class SettingsView
{
    /// The plane under a block's glyph, the glyph on it, and from the plane to the block's name.
    private const double BlockPlane = 30, BlockGlyph = 15, BlockGap = 12;

    /// How much higher than a plain line's a block's plane is, for the words under its name.
    private const double BlockTaller = 4;

    /// The card's inside: from its edges, from the picture to the words, and from the words to the buttons.
    private const double HomeCardPad = 16, HomeCardGap = 26, HomeCardButtons = 18;

    private readonly HomeNowPicture homePicture = new();
    private HomeBlockGroups? homeBlocks; // as the open page lists them
    private readonly List<(PairedCards cards, PairedLines lines)> pairs = new(); // the lines of the open page in two columns
    private Action homeCounts = () => { }; // what the page says of how many blocks there are, now

    /// The page is left: it is put together anew the next time, and its picture goes.
    private void LeaveHome()
    {
        homeBlocks = null;
        homeCounts = () => { };
        homePicture.Drop();
    }

    /// The lines that stand in two columns now (in a narrow window they are one).
    private List<PairedLines> Pairs() => [.. pairs.Where(p => p.cards.Paired).Select(p => p.lines)];

    /// The chosen line is one of those that stand in two columns: a block's, a feature's.
    private bool OnBlock => Chosen && pairs.Exists(p => sel >= p.lines.First && sel < p.lines.First + p.lines.Count);

    private void HomeBlocks(string filter)
    {
        Header(Tr("홈 블록", "Home Blocks"));
        if (collected is not null || filter.Length > 0)
        {
            foreach (string key in Home.Order().Select(w => w.Identity).ToList())
            {
                string name = Home.Name(key), about = HomeBlockWords.Line(Home.KindKey(key), looks: collected is null);
                nextTip = nextAlso = HomeBlockWords.Tip(Home.KindKey(key));
                Says(Home.IsOn(key));
                if (SkipControl(name, about, filter)) continue;
                var sw = Toggle(Home.IsOn(key), on => Home.Switch(key, on), out var flip);
                Place(name, about, () => Line(name, about, sw, lead: GlyphPlane(HomeBlockWords.Glyph(Home.KindKey(key)))), flip, null, filter);
            }
            return;
        }
        if (pageKey != current) return;
        if (homeBlocks is not { Stands: true }) homeBlocks = HomeBlockGroups.Now();
        homeCounts = () => { };
        HomeCard();
        BlockGroup(Tr("홈에 있는 블록", "On the home"), homeBlocks.Shown, () => homeBlocks?.Counts().Shown);
        BlockGroup(Tr("넣을 수 있는 블록", "Available to add"), homeBlocks.Rest, () => homeBlocks?.Counts().Left);
        homeCounts();
    }

    /// The card over the blocks: the home of now in small, how many blocks are on it, 홈 편집 and its finished homes.
    private void HomeCard()
    {
        var count = Theme.T("", AboutSize, Theme.P.TextDim);
        homeCounts += () =>
        {
            int blocks = homeBlocks!.Counts().Shown;
            count.Text = Tr($"블록 {blocks}개", $"{blocks} blocks on it");
        };
        count.Margin = new Thickness(0, 4, 0, HomeCardButtons);
        var edit = ActionButton.Make(Tr("홈 편집", "Edit Home"), true, () => host.Window.EditHome(false));
        var label = edit.Child;
        edit.Child = null;
        var pen = Theme.Glyph(G.Pen, 13, Theme.P.MainInk);
        pen.Margin = new Thickness(0, 0, 8, 0);
        edit.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { pen, label } };
        var finished = ActionButton.Make(Tr("완성된 홈", "Ready-made homes"), false, () => host.Window.EditHome(true));
        var buttons = new WrapPanel();
        foreach (var b in new[] { finished, edit })
        {
            b.Margin = new Thickness(0, 0, 8, 8);
            ((InvokeBorder)b).TakeKeyboard();
            buttons.Children.Add(b);
        }
        buttons.Margin = new Thickness(0, 0, -8, -8);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(HomeCardGap, 0, 0, 0) };
        words.Children.Add(Theme.T(Tr("지금 홈", "Current home"), 21, Theme.P.Text, Theme.Semi));
        words.Children.Add(count);
        words.Children.Add(buttons);

        var picture = homePicture.Frame();
        DockPanel.SetDock(picture, Dock.Left);
        var card = new SmoothBorder
        {
            Background = Theme.P.Card,
            CornerRadius = Radii.Card,
            Padding = new Thickness(HomeCardPad),
            Margin = new Thickness(Side, FirstGap, Side, 0),
            Child = new DockPanel { Children = { picture, words } },
        };
        stack.Children.Add(card);
        heads.Add((groupTitle, card)); // the part's name is in the page's head already
        (groupHeaded, groupShown) = (true, true);
        homeCounts += () =>
        {
            if (host.Window is { } w) homePicture.Follow(w);
        };
    }

    /// A group of blocks under its name and `count`, column by column.
    private void BlockGroup(string name, IReadOnlyList<string> keys, Func<int?> count)
    {
        if (keys.Count == 0) return;
        var number = Theme.T("", AboutSize, Theme.P.TextFaint);
        homeCounts += () => number.Text = count()?.ToString(CultureInfo.CurrentCulture);
        stack.Children.Add(HeadLine(new HeadWords(Theme.T(name, GroupSize, Theme.P.Text, Theme.Semi), number), null, null, GroupGap));
        InTwo(keys.Count, 0, (i, into) => into.Children.Add(BlockRow(keys[i])));
    }

    /// `count` lines of the open page in two columns (PairedCards), `top` under what is above them, the first half of them
    /// in the left one: `line` puts each into its card.
    private void InTwo(int count, double top, Action<int, StackPanel> line)
    {
        int from = rows.Count, left = (count + 1) / 2;
        StackPanel first = new(), second = new();
        for (int i = 0; i < count; i++) line(i, i < left ? first : second);
        var cards = new PairedCards(CardOf(first), count > 1 ? CardOf(second) : null) { Margin = new Thickness(Side, top, Side, 0) };
        stack.Children.Add(cards);
        pairs.Add((cards, new PairedLines(from, left, count)));
    }

    private Row BlockRow(string key)
    {
        string name = Home.Name(key), about = HomeBlockWords.Line(Home.KindKey(key));
        var toggle = Toggle(Home.IsOn(key), on =>
        {
            homeBlocks!.Set(key, on);
            homeCounts();
        }, out var flip);
        toggle.Margin = new Thickness(BlockGap, 0, 0, 0);
        var plane = GlyphPlane(HomeBlockWords.Glyph(Home.KindKey(key)));
        plane.Margin = new Thickness(0, 0, BlockGap, 0);
        var line = Theme.T(about, AboutSize, Theme.P.TextFaint);
        line.Margin = new Thickness(0, 1, 0, 0);
        var r = Blank(PlaneHeight + BlockTaller);
        r.Add(plane, GridLength.Auto);
        r.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Theme.T(name, TitleSize, Theme.P.Text), line } }, new GridLength(1, GridUnitType.Star));
        r.Add(toggle, GridLength.Auto);
        r.ToolTip = HomeBlockWords.Tip(Home.KindKey(key));
        Enlist(r, name, flip, null);
        return r;
    }

    private static SmoothBorder GlyphPlane(char glyph) => new()
    {
        Width = BlockPlane,
        Height = BlockPlane,
        CornerRadius = Radii.App(BlockPlane),
        Background = Theme.P.Tile,
        VerticalAlignment = VerticalAlignment.Center,
        Child = Theme.Glyph(glyph, BlockGlyph, Theme.P.TileFg),
    };

    /// QA: the picture of the home is there.
    public bool HomePictureDoneForQa => homePicture.DoneForQa;
}
