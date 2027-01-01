using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 › 런처 › 홈 블록: a card with a picture of the home as it is now and the ways to change it, then every block with its
/// switch, those on the home and, folded at first, those that can be put in, in two columns. A block switched stays where it is until the page
/// is opened again; the counts and the picture follow. Their order and place are changed in 홈 편집.
internal sealed partial class SettingsView
{
    /// The plane under a block's glyph, the glyph on it, and from the plane to the block's name.
    private const double BlockPlane = 30, BlockGlyph = 15, BlockGap = 12;

    /// How much higher than another line with words under its name a block's is, for the plane beside them.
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

    /// The chosen line is one of a group in two columns: a block's, a feature's.
    private bool OnBlock => Chosen && pairs.Exists(p => p.cards.IsAncestorOf(rows[sel].row));

    private void HomeBlocks(string filter)
    {
        Header(Tr("홈 블록", "Home Blocks"));
        if (collected is not null || filter.Length > 0)
        {
            foreach (string key in Home.Order().Select(w => w.Identity).ToList())
            {
                string name = Home.Name(key);
                var about = HomeBlockWords.Line(Home.KindKey(key), looks: collected is null);
                nextTip = nextAlso = HomeBlockWords.Tip(Home.KindKey(key));
                Says(Home.IsOn(key));
                if (SkipControl(name, about, filter)) continue;
                var sw = Toggle(Home.IsOn(key), KeptBlock(name, key, on => Home.Switch(key, on)), out var flip);
                Place(name, about, () => Line(name, about.Shown, sw, lead: GlyphPlane(HomeBlockWords.Glyph(Home.KindKey(key)))), flip, null, filter);
            }
            return;
        }
        if (pageKey != current) return;
        if (homeBlocks is not { Stands: true }) homeBlocks = HomeBlockGroups.Now();
        homeCounts = () => { };
        HomeCard();
        BlockGroup(Tr("홈에 있는 블록", "On the home"), homeBlocks.Shown, () => homeBlocks?.Counts().Shown);
        BlocksToAdd(homeBlocks.Rest, filter);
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

    /// The blocks that are not on the home, folded under how many there are.
    private void BlocksToAdd(IReadOnlyList<string> keys, string filter)
    {
        if (keys.Count == 0) return;
        cardTop = GroupGap;
        bool open = Opens("blocks", Tr("넣을 수 있는 블록", "Available to add"), filter, out var line);
        if (line?.Cells.Children[^1] is TextBlock number) homeCounts += () => number.Text = homeBlocks?.Counts().Left.ToString(CultureInfo.CurrentCulture);
        if (open) InTwo(keys.Count, CardGap, (i, into) => into.Children.Add(BlockRow(keys[i])));
    }

    /// `count` lines of the open page in two columns (PairedCards), `top` under what is above them, the first half of them
    /// in the left one and an odd one under both: `line` puts each into its card, with `rule` over all but a card's first.
    private void InTwo(int count, double top, Action<int, StackPanel> line, Brush? rule = null)
    {
        int from = rows.Count, half = count / 2;
        LevelLines left = new(), right = new();
        StackPanel last = new();
        for (int i = 0; i < count; i++) line(i, i < half ? left : i < 2 * half ? right : last);
        var cards = new PairedCards(left, right, last, lines => CardOf(lines), rule) { Margin = new Thickness(Side, top, Side, 0) };
        stack.Children.Add(cards);
        pairs.Add((cards, new PairedLines(from, half)));
    }

    private Row BlockRow(string key)
    {
        string name = Home.Name(key);
        var toggle = Toggle(Home.IsOn(key), KeptBlock(name, key, on =>
        {
            homeBlocks!.Set(key, on);
            homeCounts();
        }), out var flip);
        toggle.Margin = new Thickness(BlockGap, 0, 0, 0);
        var plane = GlyphPlane(HomeBlockWords.Glyph(Home.KindKey(key)));
        plane.Margin = new Thickness(0, 0, BlockGap, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Theme.T(name, TitleSize, Theme.P.Text) } };
        var needed = HomeBlockWords.Line(Home.KindKey(key)).Shown;
        if (needed is not null)
        {
            var line = Theme.T(needed, AboutSize, Theme.P.TextFaint);
            line.Margin = new Thickness(0, 1, 0, 0);
            words.Children.Add(line);
        }
        var r = Blank(needed is null ? null : DescribedHeight + BlockTaller);
        r.Add(plane, GridLength.Auto);
        r.Add(words, new GridLength(1, GridUnitType.Star));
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
